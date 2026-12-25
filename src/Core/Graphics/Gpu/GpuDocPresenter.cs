using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// Shared Direct2D full-document GPU cache and pan/slide presenter.
sealed class GpuDocPresenter : IDisposable
{
    Direct2DPresenter presenter;
    Bitmap docBmp;
    string docSig = "";
    int docGen = 0;
    int docH = 0;
    int docScrollY = 0;
    Bitmap topBarBmp;
    string topBarSig = "";
    int topBarGen = 0;

    public bool HasResources { get { return presenter != null || docBmp != null || topBarBmp != null; } }
    public void InvalidateSig() { docSig = ""; topBarSig = ""; }

    public static bool CanUse(Control c)
    {
        return Direct2DEngine.IsActive && !Direct2DPresenter.IsInContentionBackoff &&
               c != null && !c.IsDisposed && c.IsHandleCreated && c.Visible &&
               c.Width >= 10 && c.Height >= 10 && (c.Site == null || !c.Site.DesignMode);
    }

    public static void ShiftRectY(ref Rectangle r, int dy)
    {
        if (!r.IsEmpty) r = new Rectangle(r.X, r.Y + dy, r.Width, r.Height);
    }

    static void EnsureBitmap(ref Bitmap bmp, int w, int h)
    {
        if (bmp == null || bmp.Width != w || bmp.Height != h)
        {
            if (bmp != null) bmp.Dispose();
            bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        }
    }

    public void ReleaseTextures()
    {
        docSig = "";
        topBarSig = "";
        docH = 0;
        docScrollY = 0;
        if (presenter != null) presenter.ReleaseTextures();
        if (docBmp != null) { docBmp.Dispose(); docBmp = null; }
        if (topBarBmp != null) { topBarBmp.Dispose(); topBarBmp = null; }
    }

    public void Dispose()
    {
        ReleaseTextures();
        if (presenter != null) { presenter.Dispose(); presenter = null; }
    }

    public bool PresentPinnedHeaderDoc(
        IntPtr hwnd, int width, int height, int topH, int maxDocH,
        string docKey, Func<Graphics, int> measureDocHeight,
        Action<Graphics> paintDoc, Action<int> onBeforeFrame,
        Func<int> getDocOffsetY,
        string topKey, Action<Graphics> paintTopBar,
        Action onFramePresented)
    {
        if (width < 10 || height < 10) return false;

        if (docBmp == null || !string.Equals(docSig, docKey, StringComparison.Ordinal))
        {
            int totalContent;
            using (Bitmap tmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
            using (Graphics mg = Graphics.FromImage(tmp))
            {
                mg.SmoothingMode = SmoothingMode.AntiAlias;
                mg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                totalContent = measureDocHeight(mg);
            }
            if (totalContent <= 0 || totalContent > maxDocH)
                return false;

            EnsureBitmap(ref docBmp, width, totalContent);
            using (Graphics dg = Graphics.FromImage(docBmp))
            {
                dg.Clear(Theme.Bg);
                dg.SmoothingMode = SmoothingMode.AntiAlias;
                dg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                dg.TranslateTransform(0f, -topH);
                paintDoc(dg);
            }
            docH = totalContent;
            docSig = docKey;
            docGen++;
        }

        if (onBeforeFrame != null) onBeforeFrame(docH);
        int targetOffset = getDocOffsetY != null ? getDocOffsetY() : 0;

        if (presenter == null) presenter = new Direct2DPresenter();
        if (!presenter.BeginFrame(hwnd, width, height)) return false;

        try
        {
            presenter.Clear(Theme.Bg);
            if (docBmp != null &&
                presenter.SyncTexture(Direct2DPresenter.SlotBg, docBmp, docSig, docGen, false))
            {
                presenter.DrawTexture(Direct2DPresenter.SlotBg, new RectangleF(0f, topH + targetOffset, width, docH), 1f);
            }

            if (topBarBmp == null || topBarBmp.Width != width || topBarBmp.Height != topH ||
                !string.Equals(topBarSig, topKey, StringComparison.Ordinal))
            {
                presenter.PauseTiming();
                try
                {
                    EnsureBitmap(ref topBarBmp, width, topH);
                    using (Graphics tg = Graphics.FromImage(topBarBmp))
                    {
                        tg.Clear(Theme.Bg);
                        tg.SmoothingMode = SmoothingMode.AntiAlias;
                        tg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                        paintTopBar(tg);
                    }
                    topBarSig = topKey;
                    topBarGen++;
                }
                finally { presenter.ResumeTiming(); }
            }
            if (presenter.SyncTexture(Direct2DPresenter.SlotTopBar, topBarBmp, topBarSig, topBarGen, false))
                presenter.DrawTexture(Direct2DPresenter.SlotTopBar, new RectangleF(0f, 0f, width, topH), 1f);

            if (onFramePresented != null) onFramePresented();
            return presenter.EndFrame();
        }
        catch
        {
            presenter.EndFrame();
            return false;
        }
    }

    public bool PresentScrollableDoc(
        IntPtr hwnd, int width, int height, int maxDocH,
        int scrollY, int contentHintH, string sig, string texKeyPrefix,
        Func<Graphics, int, int> paintDoc, Action onBeforeFrame,
        float enterY, int fadeAlpha)
    {
        if (presenter == null) presenter = new Direct2DPresenter();

        bool sigMatch = string.Equals(docSig, sig, StringComparison.Ordinal) &&
                        docBmp != null && docBmp.Width == width;
        bool fullCached = sigMatch && docScrollY == 0 && docH <= maxDocH && docBmp.Height == docH;
        bool vpCached = sigMatch && docScrollY == scrollY && docBmp.Height == height;

        if (!fullCached && !vpCached)
        {
            presenter.PauseTiming();
            try
            {
                int estH = Math.Max(height, contentHintH > 0 ? Math.Min(maxDocH, contentHintH + Dimensions.Dp(24)) : height);
                EnsureBitmap(ref docBmp, width, estH);

                int totalDocH;
                using (Graphics dg = Graphics.FromImage(docBmp))
                    totalDocH = paintDoc(dg, 0);

                if (totalDocH <= maxDocH)
                {
                    int targetH = Math.Max(height, Math.Min(maxDocH, totalDocH + Dimensions.Dp(8)));
                    if (docBmp.Height < targetH || docBmp.Height > targetH + 120)
                    {
                        EnsureBitmap(ref docBmp, width, targetH);
                        using (Graphics dg = Graphics.FromImage(docBmp))
                            paintDoc(dg, 0);
                    }
                    docH = docBmp.Height;
                    docScrollY = 0;
                }
                else
                {
                    EnsureBitmap(ref docBmp, width, height);
                    using (Graphics dg = Graphics.FromImage(docBmp))
                        paintDoc(dg, scrollY);
                    docH = height;
                    docScrollY = scrollY;
                }

                docSig = sig;
                docGen++;
            }
            finally { presenter.ResumeTiming(); }
        }

        if (onBeforeFrame != null) onBeforeFrame();
        if (!presenter.BeginFrame(hwnd, width, height)) return false;

        try
        {
            presenter.Clear(Theme.Bg);
            if (docBmp != null &&
                presenter.SyncTexture(Direct2DPresenter.SlotBg, docBmp, texKeyPrefix + width + "x" + docBmp.Height, docGen, false))
            {
                if (docScrollY == 0 && docH <= maxDocH)
                {
                    int srcTop = Math.Max(0, Math.Min(docBmp.Height - 1, scrollY));
                    int drawH = Math.Min(height, docBmp.Height - srcTop);
                    if (drawH > 0)
                        presenter.DrawTexture(Direct2DPresenter.SlotBg,
                            new RectangleF(0f, enterY, width, drawH),
                            new RectangleF(0f, srcTop, width, drawH), 1f);
                }
                else
                {
                    presenter.DrawTexture(Direct2DPresenter.SlotBg, new RectangleF(0f, enterY, width, height), 1f);
                }
            }

            if (fadeAlpha > 0)
                presenter.FillSolidRect(new RectangleF(0f, 0f, width, height), Color.FromArgb(Math.Min(255, fadeAlpha), Theme.Bg));

            return presenter.EndFrame();
        }
        catch
        {
            presenter.EndFrame();
            return false;
        }
    }
}
