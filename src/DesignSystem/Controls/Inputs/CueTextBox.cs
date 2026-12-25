using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

class CueTextBox : TextBox
{
    string placeholder = "";
    Color placeholderColor = Color.Gray;

    public CueTextBox()
    {
        Cursor = AppCursors.IBeam;
    }

    public string Placeholder
    {
        get { return placeholder; }
        set
        {
            string nv = value ?? "";
            if (placeholder != nv)
            {
                placeholder = nv;
                Invalidate();
            }
        }
    }

    public Color PlaceholderColor
    {
        get { return placeholderColor; }
        set
        {
            if (placeholderColor != value)
            {
                placeholderColor = value;
                Invalidate();
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int DrawTextW(IntPtr hdc, string lpchText, int cchText, ref RECT lprc, uint format);

    [DllImport("gdi32.dll")]
    static extern int SetBkMode(IntPtr hdc, int iBkMode);

    [DllImport("gdi32.dll")]
    static extern int SetTextColor(IntPtr hdc, int crColor);

    [DllImport("gdi32.dll")]
    static extern int SetBkColor(IntPtr hdc, int crColor);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateSolidBrush(int crColor);

    [DllImport("user32.dll")]
    static extern int FillRect(IntPtr hdc, ref RECT lprc, IntPtr hbr);

    public static void DrawNativeText(Graphics g, string text, Font font, Color foreColor, Color backColor, Rectangle destRect, float alpha)
    {
        if (g == null || string.IsNullOrEmpty(text) || font == null || destRect.Width <= 1 || destRect.Height <= 1 || alpha <= 0.01f)
            return;
        using (Bitmap bmp = new Bitmap(destRect.Width, destRect.Height, PixelFormat.Format24bppRgb))
        {
            using (Graphics bg = Graphics.FromImage(bmp))
            {
                IntPtr hdc = bg.GetHdc();
                IntPtr hFont = IntPtr.Zero;
                IntPtr hBrush = IntPtr.Zero;
                IntPtr oldFont = IntPtr.Zero;
                int oldBk = 0;
                int oldBkColor = -1;
                int oldColor = -1;
                bool hasOldFont = false;
                try
                {
                    int bgWin32 = ColorTranslator.ToWin32(backColor);
                    RECT rc = new RECT { Left = 0, Top = 0, Right = destRect.Width, Bottom = destRect.Height };
                    hBrush = CreateSolidBrush(bgWin32);
                    if (hBrush != IntPtr.Zero)
                        FillRect(hdc, ref rc, hBrush);
                    hFont = font.ToHfont();
                    if (hFont != IntPtr.Zero)
                    {
                        oldFont = Gfx.SelectObject(hdc, hFont);
                        hasOldFont = true;
                    }
                    oldBkColor = SetBkColor(hdc, bgWin32);
                    oldBk = SetBkMode(hdc, 2); // OPAQUE
                    oldColor = SetTextColor(hdc, ColorTranslator.ToWin32(foreColor));
                    const uint dtFlags = 0x0000 | 0x0020 | 0x0800 | 0x8000; // DT_LEFT | DT_TOP | DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS
                    DrawTextW(hdc, text, text.Length, ref rc, dtFlags);
                }
                finally
                {
                    if (oldColor != -1) SetTextColor(hdc, oldColor);
                    if (oldBk != 0) SetBkMode(hdc, oldBk);
                    if (oldBkColor != -1) SetBkColor(hdc, oldBkColor);
                    if (hasOldFont) Gfx.SelectObject(hdc, oldFont);
                    if (hFont != IntPtr.Zero) Gfx.DeleteObject(hFont);
                    if (hBrush != IntPtr.Zero) Gfx.DeleteObject(hBrush);
                    bg.ReleaseHdc(hdc);
                }
            }
            GraphicsState st = g.Save();
            try
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.None;
                if (alpha >= 0.999f)
                {
                    g.DrawImage(bmp, destRect.X, destRect.Y, destRect.Width, destRect.Height);
                }
                else
                {
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ColorMatrix cm = new ColorMatrix();
                        cm.Matrix33 = Math.Max(0f, Math.Min(1f, alpha));
                        ia.SetColorMatrix(cm);
                        g.DrawImage(bmp, destRect, 0, 0, destRect.Width, destRect.Height, GraphicsUnit.Pixel, ia);
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }
        }
    }

    void PaintCueToHdc(IntPtr hdc)
    {
        if (hdc == IntPtr.Zero || ClientSize.Width <= 1 || ClientSize.Height <= 1) return;
        IntPtr hFont = Util.SendMessage(Handle, 0x0031, IntPtr.Zero, IntPtr.Zero); // WM_GETFONT
        int margins = Util.SendMessage(Handle, 0x00D4, IntPtr.Zero, IntPtr.Zero).ToInt32(); // EM_GETMARGINS
        int leftMargin = margins & 0xFFFF;
        int rightMargin = (margins >> 16) & 0xFFFF;
        RECT rc = new RECT
        {
            Left = leftMargin,
            Top = 0,
            Right = Math.Max(leftMargin + 1, ClientSize.Width - rightMargin),
            Bottom = ClientSize.Height
        };
        IntPtr oldFont = IntPtr.Zero;
        int oldBk = 0;
        int oldColor = 0;
        bool hasOldFont = false;
        try
        {
            if (hFont != IntPtr.Zero)
            {
                oldFont = Gfx.SelectObject(hdc, hFont);
                hasOldFont = true;
            }
            oldBk = SetBkMode(hdc, 1); // TRANSPARENT
            oldColor = SetTextColor(hdc, ColorTranslator.ToWin32(placeholderColor));
            const uint dtFlags = 0x0000 | 0x0020 | 0x0800 | 0x8000; // DT_LEFT | DT_TOP | DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS
            DrawTextW(hdc, placeholder, placeholder.Length, ref rc, dtFlags);
        }
        finally
        {
            if (oldColor != 0) SetTextColor(hdc, oldColor);
            if (oldBk != 0) SetBkMode(hdc, oldBk);
            if (hasOldFont) Gfx.SelectObject(hdc, oldFont);
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (string.IsNullOrEmpty(Text)) Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        if (string.IsNullOrEmpty(Text)) Invalidate();
    }

    static bool IsWordChar(char c)
    {
        return char.IsLetterOrDigit(c) || c == '_';
    }

    void DeletePreviousWord()
    {
        if (ReadOnly || !Enabled) return;
        if (SelectionLength > 0)
        {
            SelectedText = "";
            return;
        }
        string txt = Text ?? "";
        int pos = Math.Min(SelectionStart, txt.Length);
        if (pos <= 0) return;

        int start = pos;
        if (txt[start - 1] == '\n')
        {
            start--;
            if (start > 0 && txt[start - 1] == '\r') start--;
        }
        else if (txt[start - 1] == '\r')
        {
            start--;
        }
        else
        {
            while (start > 0 && (txt[start - 1] == ' ' || txt[start - 1] == '\t'))
                start--;
            if (start > 0 && txt[start - 1] != '\n' && txt[start - 1] != '\r')
            {
                if (IsWordChar(txt[start - 1]))
                {
                    while (start > 0 && IsWordChar(txt[start - 1]))
                        start--;
                }
                else
                {
                    while (start > 0 && !char.IsWhiteSpace(txt[start - 1]) && !IsWordChar(txt[start - 1]))
                        start--;
                }
            }
        }

        if (start < pos)
        {
            Select(start, pos - start);
            SelectedText = "";
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Control && !e.Alt && e.KeyCode == Keys.Back)
        {
            DeletePreviousWord();
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0102 && m.WParam.ToInt32() == 0x7F) return; // Block Ctrl+Backspace DEL tofu char
        base.WndProc(ref m);
        if ((m.Msg == 0x000F || m.Msg == 0x0318) && string.IsNullOrEmpty(Text) && !string.IsNullOrEmpty(placeholder) && IsHandleCreated && !IsDisposed)
        {
            try
            {
                if (m.Msg == 0x0318)
                {
                    if (m.WParam != IntPtr.Zero) PaintCueToHdc(m.WParam);
                }
                else
                {
                    IntPtr hdc = Gfx.GetDC(Handle);
                    if (hdc != IntPtr.Zero)
                    {
                        try { PaintCueToHdc(hdc); }
                        finally { Gfx.ReleaseDC(Handle, hdc); }
                    }
                }
            }
            catch { }
        }
    }
}
