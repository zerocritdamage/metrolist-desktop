using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

class Surface : Panel
{
    public Func<IntPtr, int, int, bool> GpuPaintHandler;

    public Surface() { DoubleBuffered = true; ResizeRedraw = true; }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F && GpuPaintHandler != null && Direct2DEngine.IsActive &&
            !Direct2DPresenter.IsInContentionBackoff &&
            !IsDisposed && IsHandleCreated && Visible && Width >= 10 && Height >= 10 && !DesignMode)
        {
            if (GpuPaintHandler(Handle, Width, Height))
            {
                Direct2DPresenter.ValidateWindow(Handle);
                m.Result = IntPtr.Zero;
                return;
            }
        }
        base.WndProc(ref m);
    }
}
