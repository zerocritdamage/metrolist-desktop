using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Threading;
using System.Windows.Forms;

class NewPlaylistMenuOverlay : SheetOverlayBase
{
    public sealed class MenuOption
    {
        public string Label;
        public Action OnClick;
    }

    public Action OnCreatePlaylist;
    public Action OnImportPlaylist;
    public Action OnAddLocalFolder;

    readonly List<MenuOption> items = new List<MenuOption>();
    Rectangle[] rowRects = new Rectangle[0];
    Rectangle cardRect;
    Rectangle anchorRect;
    int hoverIdx = -1;
    int itemsGen = 0;

    public NewPlaylistMenuOverlay()
    {
    }

    public void ShowMenu(Control host, Rectangle fabBounds)
    {
        List<MenuOption> defaults = new List<MenuOption>
        {
            new MenuOption { Label = "Create playlist", OnClick = OnCreatePlaylist },
            new MenuOption { Label = "Import playlist", OnClick = OnImportPlaylist },
            new MenuOption { Label = "Add local folder", OnClick = OnAddLocalFolder }
        };
        ShowMenu(host, fabBounds, defaults);
    }

    public void ShowMenu(Control host, Rectangle fabBounds, IList<MenuOption> options)
    {
        items.Clear();
        if (options != null)
        {
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] != null) items.Add(options[i]);
            }
        }
        itemsGen++;
        anchorRect = fabBounds;
        CaptureHostBackdrop(host);
        ComputeRects();
        hoverIdx = -1;
        AnimateSheetOpen("menu", 0f, 180, null);
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        AnimateSheetClose("menu", 160, immediate, false, null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Anim.Cancel(Anim.K(this, "menu"));
        base.Dispose(disposing);
    }

    void ComputeRects()
    {
        ComputeRects(0);
    }

    void ComputeRects(int yOff)
    {
        int count = Math.Max(1, items.Count);
        if (rowRects == null || rowRects.Length != items.Count)
            rowRects = new Rectangle[items.Count];

        int maxTextW = 0;
        for (int i = 0; i < items.Count; i++)
        {
            int w = (int)Math.Ceiling(Txt.MeasureExact(items[i].Label ?? "", Theme.BodyMed));
            if (w > maxTextW) maxTextW = w;
        }
        maxTextW += Dimensions.Dp(2);

        int outerPadX = Dimensions.Dp(6);
        int textInsetX = Dimensions.Dp(14);
        int minCardW = Dimensions.Dp(132);
        int maxCardW = Math.Max(minCardW, Width - Dimensions.Dp(24));
        int cardW = Math.Max(minCardW, Math.Min(maxCardW, maxTextW + (outerPadX + textInsetX) * 2));

        int rowH = Dimensions.Dp(42);
        int padY = Dimensions.Dp(8);
        int cardH = rowH * count + padY * 2;
        int x = anchorRect.Width > 0
            ? Math.Max(Dimensions.Dp(12), Math.Min(Width - cardW - Dimensions.Dp(12), anchorRect.Right - cardW))
            : Math.Max(Dimensions.Dp(12), Width - cardW - Dimensions.Dp(16));
        int y = (anchorRect.Height > 0
            ? Math.Max(Dimensions.Dp(12), anchorRect.Top - cardH - Dimensions.Dp(8))
            : Math.Max(Dimensions.Dp(12), Height - cardH - Dimensions.Dp(90))) + yOff;
        cardRect = new Rectangle(x, y, cardW, cardH);
        for (int i = 0; i < items.Count; i++)
            rowRects[i] = new Rectangle(x + outerPadX, y + padY + rowH * i, cardW - outerPadX * 2, rowH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int next = -1;
        for (int i = 0; i < rowRects.Length; i++)
        {
            if (rowRects[i].Contains(e.Location)) { next = i; break; }
        }
        Cursor = next >= 0 ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverIdx) { hoverIdx = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        for (int i = 0; i < rowRects.Length; i++)
        {
            if (rowRects[i].Contains(e.Location))
            {
                Action act = items[i].OnClick;
                CloseOverlay(true);
                if (act != null) act();
                return;
            }
        }
        CloseOverlay(false);
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        int pad = Dimensions.Dp(8);
        ComputeRects(0);
        settledBounds = Rectangle.Inflate(cardRect, pad, pad);
        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(10));
        ComputeRects(yOff);
        drawBounds = Rectangle.Inflate(cardRect, pad, pad);
        dimAlpha = (int)Math.Round(42f * t);
        sheetOpacity = t;
        contentSig = string.Concat(
            settledBounds.Width.ToString(), "x", settledBounds.Height.ToString(), "|",
            itemsGen.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.SurfaceContainerHigh.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            hoverIdx.ToString());
        return true;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        ComputeRects(0);
        PaintNewMenuCard(g, 1f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(42f * t));

        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(10));
        ComputeRects(yOff);
        PaintNewMenuCard(g, t);
    }

    void PaintNewMenuCard(Graphics g, float t)
    {
        float rad = Dimensions.DpF(18f);
        RectangleF rf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);

        using (SolidBrush sh = new SolidBrush(Color.FromArgb((int)Math.Round(75f * t), 0, 0, 0)))
            Gfx.FillRoundF(g, new RectangleF(rf.X, rf.Y + 4f, rf.Width, rf.Height), rad, sh);
        using (SolidBrush bg = new SolidBrush(Theme.SurfaceContainerHigh))
            Gfx.FillRoundF(g, rf, rad, bg);
        using (Pen bd = new Pen(Color.FromArgb((int)Math.Round(80f * t), Theme.OutlineVariant), 1f))
        using (GraphicsPath gp = Gfx.RoundF(rf, rad))
            g.DrawPath(bd, gp);

        for (int i = 0; i < items.Count && i < rowRects.Length; i++)
            DrawMenuRow(g, rowRects[i], items[i].Label ?? "", hoverIdx == i);
    }

    static void DrawMenuRow(Graphics g, Rectangle r, string text, bool hot)
    {
        if (hot)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Text)))
                Gfx.FillRoundF(g, new RectangleF(r.X, r.Y + Dimensions.DpF(2f), r.Width, r.Height - Dimensions.DpF(4f)), Dimensions.DpF(12f), hb);
        }
        Txt.Draw(g, text, Theme.BodyMed, hot ? Theme.Accent : Theme.Text,
            new RectangleF(r.X + Dimensions.Dp(14), r.Y, Math.Max(1, r.Width - Dimensions.Dp(28)), r.Height), 0);
    }
}

class CreatePlaylistOverlay : SheetOverlayBase
{
    public Action<string> OnCreated;

    readonly CueTextBox tbInput;
    Rectangle cardRect, inputRect, tbInputBounds, cancelRect, createRect;
    int hoverBtn = -1;

    public CreatePlaylistOverlay()
    {
        tbInput = new CueTextBox();
        tbInput.BorderStyle = BorderStyle.None;
        tbInput.Font = Theme.Body;
        tbInput.Placeholder = "Playlist name";
        tbInput.PlaceholderColor = Theme.Muted;
        tbInput.Visible = false;
        tbInput.GotFocus += delegate { Invalidate(); };
        tbInput.LostFocus += delegate { Invalidate(); };
        tbInput.TextChanged += delegate { Invalidate(); };
        tbInput.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; TrySubmit(); }
            else if (e.KeyCode == Keys.Escape) { e.Handled = true; e.SuppressKeyPress = true; CloseOverlay(false); }
        };
        Controls.Add(tbInput);
    }

    public void ShowDialogOverlay(Control host)
    {
        CaptureHostBackdrop(host);
        tbInput.Text = "";
        tbInput.Visible = false;
        ComputeRects();
        ApplyInputTheme();
        hoverBtn = -1;
        AnimateSheetOpen("dlg", 0f, 180, delegate
        {
            if (IsDisposed || closing) return;
            ComputeRects(0);
            tbInput.Visible = true;
            try { tbInput.Focus(); } catch { }
            Invalidate();
        });
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        tbInput.Visible = false;
        AnimateSheetClose("dlg", 160, immediate, false, null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Anim.Cancel(Anim.K(this, "dlg"));
        base.Dispose(disposing);
    }

    void ApplyInputTheme()
    {
        Color fieldBg = Theme.SurfaceContainerHigh;
        if (tbInput.BackColor != fieldBg) tbInput.BackColor = fieldBg;
        if (tbInput.ForeColor != Theme.Text) tbInput.ForeColor = Theme.Text;
        tbInput.PlaceholderColor = Theme.Muted;
    }

    void ComputeRects()
    {
        ComputeRects(0);
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Max(Dimensions.Dp(260), Math.Min(Math.Max(260, Width - Dimensions.Dp(40)), Dimensions.Dp(320)));
        int cardH = Dimensions.Dp(200);
        int x = (Width - cardW) / 2;
        int y = (Height - cardH) / 2 + yOff;
        int pad = Dimensions.Dp(24);
        cardRect = new Rectangle(x, y, cardW, cardH);

        inputRect = new Rectangle(x + pad, y + Dimensions.Dp(74), cardW - pad * 2, Dimensions.Dp(48));
        int inH = Math.Max(14, tbInput.PreferredHeight);
        int inY = inputRect.Y + (inputRect.Height - inH) / 2;
        int inX = inputRect.X + Dimensions.Dp(14);
        int inW = Math.Max(60, inputRect.Width - Dimensions.Dp(28));
        tbInputBounds = new Rectangle(inX, inY, inW, inH);
        tbInput.SetBounds(inX, inY, inW, inH);

        int btnH = Dimensions.Dp(36);
        int btnY = cardRect.Bottom - btnH - Dimensions.Dp(18);
        int createW = (int)Math.Ceiling(Txt.Measure("Create playlist", Theme.BodyBold)) + Dimensions.Dp(24);
        int cancelW = (int)Math.Ceiling(Txt.Measure("Cancel", Theme.BodyBold)) + Dimensions.Dp(24);
        createRect = new Rectangle(cardRect.Right - pad - createW + Dimensions.Dp(8), btnY, createW, btnH);
        cancelRect = new Rectangle(createRect.Left - cancelW - Dimensions.Dp(6), btnY, cancelW, btnH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        bool canCreate = !string.IsNullOrWhiteSpace(tbInput.Text);
        int next = cancelRect.Contains(e.Location) ? 0
                 : (canCreate && createRect.Contains(e.Location) ? 1 : -1);
        Cursor = (next >= 0 || inputRect.Contains(e.Location)) ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverBtn) { hoverBtn = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (inputRect.Contains(e.Location)) { tbInput.Focus(); return; }
        if (cancelRect.Contains(e.Location)) { CloseOverlay(false); return; }
        if (createRect.Contains(e.Location)) { TrySubmit(); return; }
        if (!cardRect.Contains(e.Location)) CloseOverlay(false);
    }

    void TrySubmit()
    {
        string name = (tbInput.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name)) return;
        CloseOverlay(true);
        if (OnCreated != null) OnCreated(name);
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects(0);
        ApplyInputTheme();
        bool ok = DescribeSlideModalGpu(cardRect, 0, 18, 145f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            Width.ToString(), "x", Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.LightMode ? "1" : "0", "|", Theme.Accent.ToArgb().ToString(), "|", M3Dialogs.ModalBg.ToArgb().ToString(), "|",
            hoverBtn.ToString(), "|", tbInput.Focused ? "1" : "0", "|", tbInput.Text ?? "");
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintModalCardContent(g, 1f);
    }

    void PaintModalCardContent(Graphics g, float alpha)
    {
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cardRf, alpha, true);

        int pad = Dimensions.Dp(24);
        Txt.Draw(g, "Create playlist", Theme.PxFont("Segoe UI Semibold", 17f), Theme.Text,
            new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(22), cardRect.Width - pad * 2, Dimensions.Dp(34)), 0);

        float inRad = Dimensions.DpF(10f);
        using (Pen ip = new Pen(tbInput.Focused ? Theme.Accent : Theme.OutlineVariant, tbInput.Focused ? 1.5f : 1f))
        using (GraphicsPath igp = Gfx.RoundF(new RectangleF(inputRect.X, inputRect.Y, inputRect.Width, inputRect.Height), inRad))
            g.DrawPath(ip, igp);
        if (!tbInput.Visible)
        {
            Txt.Draw(g,
                string.IsNullOrEmpty(tbInput.Text) ? "Playlist name" : tbInput.Text,
                Theme.Body,
                string.IsNullOrEmpty(tbInput.Text) ? Theme.Muted : Theme.Text,
                new RectangleF(tbInputBounds.X, tbInputBounds.Y, Math.Max(1, tbInputBounds.Width), tbInputBounds.Height),
                0);
        }

        bool canCreate = !string.IsNullOrWhiteSpace(tbInput.Text);
        M3Buttons.DrawButton(g, cancelRect, "Cancel", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, hoverBtn == 0 ? 1f : 0f, 0f, true);
        M3Buttons.DrawButton(g, createRect, "Create playlist", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, canCreate && hoverBtn == 1 ? 1f : 0f, 0f, canCreate);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(145f * t));

        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(18));
        ComputeRects(yOff);
        ApplyInputTheme();
        PaintModalCardContent(g, t);
    }
}

class EditCoverOverlay : SheetOverlayBase
{
    Rectangle cardRect, chooseRect, removeRect, closeRect;
    bool hasCustomCover;
    Action onChoose, onRemove;
    int hoverBtn = -1;

    public EditCoverOverlay()
    {
    }

    public void ShowDialogOverlay(Control host, bool hasCover, Action chooseAction, Action removeAction)
    {
        hasCustomCover = hasCover;
        onChoose = chooseAction;
        onRemove = removeAction;
        hoverBtn = -1;
        CaptureHostBackdrop(host);
        ComputeRects(0);
        AnimateSheetOpen("editcov", 0f, 180, null);
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false, null);
    }

    public void CloseOverlay(bool immediate)
    {
        CloseOverlay(immediate, null);
    }

    void CloseOverlay(bool immediate, Action afterClose)
    {
        AnimateSheetClose("editcov", 160, immediate, false, afterClose);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Anim.Cancel(Anim.K(this, "editcov"));
        base.Dispose(disposing);
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Max(Dimensions.Dp(260), Math.Min(Math.Max(260, Width - Dimensions.Dp(40)), Dimensions.Dp(316)));
        int cardH = hasCustomCover ? Dimensions.Dp(208) : Dimensions.Dp(168);
        int x = (Width - cardW) / 2;
        int y = (Height - cardH) / 2 + yOff;
        int pad = Dimensions.Dp(24);
        cardRect = new Rectangle(x, y, cardW, cardH);

        int btnH = Dimensions.Dp(38);
        chooseRect = new Rectangle(x + pad - Dimensions.Dp(12), y + Dimensions.Dp(66), cardW - (pad - Dimensions.Dp(12)) * 2, btnH);
        removeRect = hasCustomCover
            ? new Rectangle(chooseRect.X, chooseRect.Bottom + Dimensions.Dp(4), chooseRect.Width, btnH)
            : Rectangle.Empty;

        int closeW = (int)Math.Ceiling(Txt.Measure("Close", Theme.BodyBold)) + Dimensions.Dp(24);
        int closeH = Dimensions.Dp(36);
        closeRect = new Rectangle(cardRect.Right - Dimensions.Dp(20) - closeW, cardRect.Bottom - Dimensions.Dp(16) - closeH, closeW, closeH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects(0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int next = chooseRect.Contains(e.Location) ? 0
                 : (hasCustomCover && removeRect.Contains(e.Location) ? 1 : (closeRect.Contains(e.Location) ? 2 : -1));
        Cursor = next >= 0 ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverBtn) { hoverBtn = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (chooseRect.Contains(e.Location))
        {
            Action act = onChoose;
            CloseOverlay(true, act);
            return;
        }
        if (hasCustomCover && removeRect.Contains(e.Location))
        {
            Action act = onRemove;
            CloseOverlay(false, act);
            return;
        }
        if (closeRect.Contains(e.Location) || !cardRect.Contains(e.Location))
        {
            CloseOverlay(false, null);
        }
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects(0);
        bool ok = DescribeSlideModalGpu(cardRect, 0, 18, 145f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            Width.ToString(), "x", Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.LightMode ? "1" : "0", "|", Theme.Accent.ToArgb().ToString(), "|", M3Dialogs.ModalBg.ToArgb().ToString(), "|",
            hasCustomCover ? "1" : "0", "|", hoverBtn.ToString());
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintModalCardContent(g, 1f);
    }

    void PaintModalCardContent(Graphics g, float alpha)
    {
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cardRf, alpha, true);

        int pad = Dimensions.Dp(24);
        Txt.Draw(g, "Edit playlist cover", Theme.PxFont("Segoe UI Semibold", 17f), Theme.Text,
            new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(22), cardRect.Width - pad * 2, Dimensions.Dp(32)), 0);

        if (hoverBtn == 0)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Accent)))
                Gfx.FillRoundF(g, new RectangleF(chooseRect.X, chooseRect.Y, chooseRect.Width, chooseRect.Height), chooseRect.Height * 0.5f, hb);
        }
        Txt.Draw(g, "Choose image", Theme.BodyMed, Theme.Accent,
            new RectangleF(chooseRect.X + Dimensions.Dp(12), chooseRect.Y, chooseRect.Width - Dimensions.Dp(24), chooseRect.Height), 0);

        if (hasCustomCover)
        {
            if (hoverBtn == 1)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Error)))
                    Gfx.FillRoundF(g, new RectangleF(removeRect.X, removeRect.Y, removeRect.Width, removeRect.Height), removeRect.Height * 0.5f, hb);
            }
            Txt.Draw(g, "Remove custom image", Theme.BodyMed, Theme.Error,
                new RectangleF(removeRect.X + Dimensions.Dp(12), removeRect.Y, removeRect.Width - Dimensions.Dp(24), removeRect.Height), 0);
        }

        M3Buttons.DrawButton(g, closeRect, "Close", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, hoverBtn == 2 ? 1f : 0f, 0f, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(145f * t));

        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(18));
        ComputeRects(yOff);
        PaintModalCardContent(g, t);
    }
}
