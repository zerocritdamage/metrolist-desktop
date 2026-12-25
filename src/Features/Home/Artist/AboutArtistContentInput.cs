using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static partial class AboutArtistDialog
{
    sealed partial class AboutArtistOverlay
    {
        public void CloseScreen()
        {
            if (IsDisposed || closing) return;
            closing = true;
            Anim.Cancel(Anim.K(this, "aboutOpen"));
            Anim.Run(Anim.K(this, "aboutOpen"), openAnim, 0f, 140, Anim.InOut,
                delegate(float v) { if (!IsDisposed) { openAnim = v; Invalidate(); } },
                delegate
                {
                    if (!IsDisposed) CloseImmediate();
                });
        }

        public void CloseImmediate()
        {
            if (activeOverlay == this) activeOverlay = null;
            if (IsDisposed) return;
            Anim.Cancel(Anim.K(this, "aboutOpen"));
            if (shimmerTimer != null) { shimmerTimer.Stop(); shimmerTimer.Dispose(); shimmerTimer = null; }
            DisposeGpuResources();
            try
            {
                if (Parent != null) Parent.Controls.Remove(this);
            }
            catch { }
            if (heroPhoto != null) { try { heroPhoto.Dispose(); } catch { } heroPhoto = null; }
            ArtLoader.TrimCaches(false);
            ArtLoader.DrainDisposeQueue();
            AppWindow.TrimWorkingSet();
            Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Anim.Cancel(Anim.K(this, "aboutOpen"));
                if (shimmerTimer != null) { shimmerTimer.Stop(); shimmerTimer.Dispose(); shimmerTimer = null; }
                DisposeGpuResources();
                if (heroPhoto != null) { try { heroPhoto.Dispose(); } catch { } heroPhoto = null; }
            }
            base.Dispose(disposing);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Escape || keyData == Keys.Up || keyData == Keys.Down)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                CloseScreen();
            }
            else if (e.KeyCode == Keys.Down)
            {
                Anim.SmoothScroll(this, "aascroll", scrollY, ref scrollTarget, Dimensions.Dp(80), maxScrollY, 180,
                    delegate(int v) { scrollY = v; Invalidate(); });
            }
            else if (e.KeyCode == Keys.Up)
            {
                Anim.SmoothScroll(this, "aascroll", scrollY, ref scrollTarget, -Dimensions.Dp(80), maxScrollY, 180,
                    delegate(int v) { scrollY = v; Invalidate(); });
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!genresRowRect.IsEmpty && genresRowRect.Contains(e.Location) && genresMaxScrollX > 0f)
            {
                Anim.SmoothScrollF(this, "aagenres", genresScrollX, ref genresScrollTargetX, -e.Delta * 0.6f, genresMaxScrollX, 180,
                    delegate(float v) { genresScrollX = v; Invalidate(); });
                return;
            }
            ScrollByWheel(e.Delta);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            dragStartPt = e.Location;
            dragStartGenresX = genresScrollX;
            dragMoved = false;
            Anim.Cancel(Anim.K(this, "aascroll"));
            if (!genresRowRect.IsEmpty && genresRowRect.Contains(e.Location) && genresMaxScrollX > 0f)
                dragMode = 3;
            else
            {
                dragMode = 1;
                touchScroll.Begin(this, "aascroll", e.Location, scrollY, maxScrollY);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragMode != 0 && e.Button == MouseButtons.Left)
            {
                int dx = e.X - dragStartPt.X;
                int dy = e.Y - dragStartPt.Y;
                if (dragMode == 3)
                {
                    if (!dragMoved && Math.Abs(dy) > Math.Abs(dx) + 8 && Math.Abs(dy) > 10)
                    {
                        dragMode = 1;
                        touchScroll.Begin(this, "aascroll", e.Location, scrollY, maxScrollY);
                    }
                    else if (Math.Abs(dx) > 6)
                    {
                        dragMoved = true;
                        Cursor = AppCursors.Grabbing;
                        Anim.SetScrollDirectF(this, "aagenres", ref genresScrollX, ref genresScrollTargetX, dragStartGenresX - dx, genresMaxScrollX);
                        Invalidate();
                        return;
                    }
                }
                if (dragMode == 1 && touchScroll.Move(this, "aascroll", e, ref scrollY, ref scrollTarget, maxScrollY,
                    delegate { dragMoved = true; },
                    delegate { Invalidate(); }))
                {
                    return;
                }
            }

            int hk = 0, hi = -1;
            if (backBtnRect.Contains(e.Location)) hk = 1;
            else if (!lfmBioToggleRect.IsEmpty && lfmBioToggleRect.Contains(e.Location)) hk = 2;
            else if (!lfmReadMoreRect.IsEmpty && lfmReadMoreRect.Contains(e.Location)) hk = 3;
            else if (!ytBioToggleRect.IsEmpty && ytBioToggleRect.Contains(e.Location)) hk = 4;
            else if (!lfmHintRect.IsEmpty && lfmHintRect.Contains(e.Location)) hk = 6;
            else
            {
                for (int i = 0; i < simItemRects.Count; i++)
                {
                    if (simItemRects[i].Contains(e.Location)) { hk = 5; hi = i; break; }
                }
            }
            if (hk != hoverKind || hi != hoverIdx)
            {
                hoverKind = hk;
                hoverIdx = hi;
                Cursor = hk != 0 ? AppCursors.Hand : AppCursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverKind != 0)
            {
                hoverKind = 0;
                hoverIdx = -1;
                Cursor = AppCursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasMoved = dragMoved;
            int wasMode = dragMode;
            dragMode = 0;
            dragMoved = false;
            if (wasMode == 1)
            {
                bool vertDragged = touchScroll.End(this, "aascroll", ref scrollY, ref scrollTarget, maxScrollY,
                    delegate(int v) { scrollY = v; Invalidate(); });
                wasMoved = wasMoved || vertDragged;
            }
            else
            {
                touchScroll.Cancel();
            }
            Capture = false;
            if (wasMoved) Cursor = AppCursors.Default;
            if (e.Button != MouseButtons.Left || wasMoved) return;

            if (backBtnRect.Contains(e.Location))
            {
                CloseScreen();
                return;
            }
            if (!lfmReadMoreRect.IsEmpty && lfmReadMoreRect.Contains(e.Location))
            {
                try { Process.Start("https://www.last.fm/music/" + EncodeLastFmArtist(canonicalName)); } catch { }
                return;
            }
            if (!lfmBioCardRect.IsEmpty && lfmBioCardRect.Contains(e.Location))
            {
                lfmBioExpanded = !lfmBioExpanded;
                Invalidate();
                return;
            }
            if (!bioCardRect.IsEmpty && bioCardRect.Contains(e.Location))
            {
                bioExpanded = !bioExpanded;
                Invalidate();
                return;
            }
            if (!lfmHintRect.IsEmpty && lfmHintRect.Contains(e.Location))
            {
                try { Process.Start("https://www.last.fm/music/" + EncodeLastFmArtist(canonicalName)); } catch { }
                return;
            }

            for (int i = 0; i < simItemRects.Count && i < simDisplayNames.Count; i++)
            {
                if (simItemRects[i].Contains(e.Location))
                {
                    string clickedName = simDisplayNames[i];
                    string matchedId = "";
                    string matchedThumb = "";
                    for (int yi = 0; yi < ytSimilar.Count; yi++)
                    {
                        if (string.Equals(ytSimilar[yi].Key, clickedName, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedId = ytSimilar[yi].Value ?? "";
                            if (yi < ytSimThumbs.Count) matchedThumb = ytSimThumbs[yi] ?? "";
                            break;
                        }
                    }
                    CloseImmediate();
                    if (onSimilarClick != null) onSimilarClick(clickedName, matchedId, matchedThumb);
                    return;
                }
            }
        }
    }
}
