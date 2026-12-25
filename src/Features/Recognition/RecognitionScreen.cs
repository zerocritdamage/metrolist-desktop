using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// 1:1 port of ui/screens/RecognitionScreen.kt & RecognitionHistoryScreen.kt
// Hosted as a native full-screen overlay inside AppWindow (no detached popup Form).
static partial class RecognitionDialog
{
    static RecognitionOverlay activeOverlay;

    public static bool IsOpen
    {
        get { return activeOverlay != null && !activeOverlay.IsDisposed && activeOverlay.Visible; }
    }

    public static void Show(IWin32Window owner, Action<RecognitionMatch> onPlayMatch)
    {
        Form host = owner as Form;
        if (host == null && owner != null)
            host = Control.FromHandle(owner.Handle) as Form;
        if (host == null || host.IsDisposed) return;

        CloseIfOpen();

        RecognitionOverlay ov = new RecognitionOverlay(host, onPlayMatch);
        activeOverlay = ov;
        AppWindow mf = host as AppWindow;
        int topY = mf != null ? mf.TitleBarHeight : 0;
        ov.SetBounds(0, topY, host.ClientSize.Width, Math.Max(1, host.ClientSize.Height - topY));
        ov.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        host.Controls.Add(ov);
        ov.BringToFront();
        ov.Focus();
        ov.BeginSession();
    }

    public static void LayoutIfOpen(int w, int h, int topY)
    {
        if (!IsOpen) return;
        activeOverlay.SetBounds(0, topY, Math.Max(1, w), Math.Max(1, h - topY));
        activeOverlay.BringToFront();
    }

    public static void CloseIfOpen()
    {
        if (activeOverlay != null)
        {
            RecognitionOverlay old = activeOverlay;
            activeOverlay = null;
            if (!old.IsDisposed) old.CloseOverlay();
        }
    }

    sealed partial class RecognitionOverlay : Control, IOverlayComponent
    {
        readonly Form host;
        readonly Action<RecognitionMatch> onPlayMatch;
        readonly System.Windows.Forms.Timer animTimer;
        readonly CueTextBox histSearchTb = new CueTextBox();
        readonly List<Rectangle> histRowRects = new List<Rectangle>();
        readonly List<Rectangle> histDelRects = new List<Rectangle>();
        readonly List<RecognitionMatch> histShown = new List<RecognitionMatch>();

        int tabIdx = 0; // 0 = Listen, 1 = History
        bool listening = false;
        bool processing = false;
        float audioLevel = 0f;
        float pulsePhase = 0f;
        float enterAnim = 0f;
        string statusText = "Tap to identify music";
        string errorText = "";
        RecognitionMatch match;
        List<RecognitionMatch> history = new List<RecognitionMatch>();

        Rectangle hdrBackBtnRect, hdrHistoryBtnRect, searchBarRect, clearSearchRect, micBtnRect;
        Rectangle playBtnRect, searchBtnRect, againBtnRect, clearHistRect;
        string histQuery = "";
        int scrollY = 0;
        int scrollTarget = 0;
        int contentH = 0;
        int hoverId = -1;
        bool cancelled = false;
        bool closing = false;
        int sessionSeq = 0;

        public RecognitionOverlay(Form hostForm, Action<RecognitionMatch> onPlayCallback)
        {
            host = hostForm;
            onPlayMatch = onPlayCallback;

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            TabStop = true;

            history = MusicRecognitionService.GetHistory();

            histSearchTb.BorderStyle = BorderStyle.None;
            histSearchTb.Font = Theme.PxFont("Segoe UI", 11f);
            histSearchTb.BackColor = Theme.SurfaceContainerHighest;
            histSearchTb.ForeColor = Theme.Text;
            histSearchTb.Placeholder = "Search recognition history...";
            histSearchTb.PlaceholderColor = Theme.Muted;
            histSearchTb.Visible = false;
            histSearchTb.TextChanged += delegate
            {
                histQuery = histSearchTb.Text.Trim();
                Anim.ResetScroll(this, "recscroll", ref scrollY, ref scrollTarget);
                Invalidate();
            };
            histSearchTb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    HandleEscapeKey();
                }
            };
            Controls.Add(histSearchTb);

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = Anim.EcoMode ? 50 : 33;
            animTimer.Tick += delegate
            {
                if (listening || processing)
                {
                    int targetInt = Anim.EcoMode ? 50 : 33;
                    if (animTimer.Interval != targetInt) animTimer.Interval = targetInt;
                    pulsePhase += targetInt / 1000f;
                    int topH = Dimensions.TopAppBarHeight;
                    if (tabIdx == 0 && Height > topH)
                        Invalidate(new Rectangle(0, topH, Width, Height - topH));
                    else
                        Invalidate();
                }
                else
                {
                    animTimer.Stop();
                }
            };
        }

        public void BeginSession()
        {
            enterAnim = 0f;
            Anim.Run(Anim.K(this, "recEnter"), 0f, 1f, 210, Anim.OutQuart,
                delegate(float v) { if (!IsDisposed) { enterAnim = v; Invalidate(); } },
                delegate { if (!IsDisposed) { enterAnim = 1f; Invalidate(); } });
            StartRecognition();
        }

        public bool HandleEscapeKey()
        {
            if (tabIdx == 1)
            {
                tabIdx = 0;
                LayoutHistorySearchBox();
                Focus();
                Invalidate();
                return true;
            }
            CloseOverlay();
            return true;
        }

        public void CloseOverlay()
        {
            if (closing) return;
            closing = true;
            cancelled = true;
            sessionSeq++;
            Anim.Cancel(Anim.K(this, "recEnter"));
            if (animTimer != null) animTimer.Stop();
            DisposeGpuResources();
            if (activeOverlay == this) activeOverlay = null;

            Control parentCtrl = Parent;
            if (parentCtrl != null && !parentCtrl.IsDisposed)
                parentCtrl.Controls.Remove(this);
            Dispose();
            if (host != null && !host.IsDisposed)
                host.Focus();
        }

        void LayoutHistorySearchBox()
        {
            bool show = (tabIdx == 1);
            if (!show)
            {
                if (histSearchTb.Visible) histSearchTb.Visible = false;
                searchBarRect = Rectangle.Empty;
                clearSearchRect = Rectangle.Empty;
                return;
            }
            int topH = Dimensions.TopAppBarHeight;
            int pad = Dimensions.GridScreenPadding;
            int barH = Dimensions.Dp(44);
            searchBarRect = new Rectangle(pad, topH + Dimensions.Dp(6), Math.Max(140, Width - pad * 2), barH);
            if (histSearchTb.BackColor != Theme.SurfaceContainerHighest) histSearchTb.BackColor = Theme.SurfaceContainerHighest;
            if (histSearchTb.ForeColor != Theme.Text) histSearchTb.ForeColor = Theme.Text;
            if (histSearchTb.PlaceholderColor != Theme.Muted) histSearchTb.PlaceholderColor = Theme.Muted;
            int lp = Dimensions.Dp(42);
            int rp = Dimensions.Dp(38);
            int tbTop = searchBarRect.Y + (searchBarRect.Height - histSearchTb.Height) / 2;
            Rectangle targetTbRect = new Rectangle(searchBarRect.X + lp, tbTop, Math.Max(60, searchBarRect.Width - lp - rp), histSearchTb.Height);
            if (histSearchTb.Bounds != targetTbRect)
                histSearchTb.Bounds = targetTbRect;
            clearSearchRect = !string.IsNullOrEmpty(histSearchTb.Text)
                ? new Rectangle(searchBarRect.Right - Dimensions.Dp(36), searchBarRect.Y + (searchBarRect.Height - Dimensions.Dp(28)) / 2, Dimensions.Dp(28), Dimensions.Dp(28))
                : Rectangle.Empty;
            if (!histSearchTb.Visible) histSearchTb.Visible = true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutHistorySearchBox();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                HandleEscapeKey();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (tabIdx != 1) return;
            int bodyTop = Dimensions.TopAppBarHeight + Dimensions.Dp(62);
            int viewH = Math.Max(100, Height - bodyTop);
            int maxS = Math.Max(0, contentH - viewH);
            Anim.SmoothScroll(this, "recscroll", scrollY, ref scrollTarget, -e.Delta * 0.65f, maxS, 200,
                delegate(int v) { scrollY = v; Invalidate(); });
        }

        int HitTest(Point pt)
        {
            if (hdrBackBtnRect.Contains(pt)) return 1;
            if (tabIdx == 0)
            {
                if (hdrHistoryBtnRect.Contains(pt)) return 2;
                if (match != null)
                {
                    if (playBtnRect.Contains(pt)) return 10;
                    if (searchBtnRect.Contains(pt)) return 11;
                    if (againBtnRect.Contains(pt)) return 12;
                }
                else if (micBtnRect.Contains(pt)) return 3;
            }
            else
            {
                if (!clearSearchRect.IsEmpty && clearSearchRect.Contains(pt)) return 21;
                if (clearHistRect.Contains(pt)) return 20;
                for (int i = 0; i < histDelRects.Count; i++)
                    if (histDelRects[i].Contains(pt)) return 2000 + i;
                for (int i = 0; i < histRowRects.Count; i++)
                    if (histRowRects[i].Contains(pt)) return 1000 + i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h != hoverId) { hoverId = h; Invalidate(); }
            bool overSearch = tabIdx == 1 && searchBarRect.Contains(e.Location) && h != 21;
            Cursor = (h >= 0) ? AppCursors.Hand : (overSearch ? AppCursors.IBeam : AppCursors.Default);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverId != -1) { hoverId = -1; Invalidate(); }
            Cursor = AppCursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.XButton1)
            {
                HandleEscapeKey();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            if (hit == 1)
            {
                if (tabIdx == 1)
                {
                    tabIdx = 0;
                    LayoutHistorySearchBox();
                    Focus();
                    Invalidate();
                }
                else
                {
                    CloseOverlay();
                }
            }
            else if (hit == 2 && tabIdx != 1)
            {
                tabIdx = 1;
                Anim.ResetScroll(this, "recscroll", ref scrollY, ref scrollTarget);
                LayoutHistorySearchBox();
                Invalidate();
            }
            else if (hit == 3)
            {
                ToggleListen();
            }
            else if (hit == 10 && match != null)
            {
                RecognitionMatch picked = match;
                CloseOverlay();
                if (onPlayMatch != null) onPlayMatch(picked);
            }
            else if (hit == 11 && match != null)
            {
                RecognitionMatch picked = match;
                if (picked != null) picked.YouTubeVideoId = "";
                CloseOverlay();
                if (onPlayMatch != null) onPlayMatch(picked);
            }
            else if (hit == 12)
            {
                ToggleListen();
            }
            else if (hit == 21)
            {
                histSearchTb.Clear();
                histSearchTb.Focus();
            }
            else if (hit == 20)
            {
                MusicRecognitionService.ClearHistory();
                history = MusicRecognitionService.GetHistory();
                Invalidate();
            }
            else if (hit >= 2000)
            {
                int idx = hit - 2000;
                if (idx >= 0 && idx < histShown.Count)
                {
                    MusicRecognitionService.RemoveHistory(histShown[idx]);
                    history = MusicRecognitionService.GetHistory();
                    Invalidate();
                }
            }
            else if (hit >= 1000)
            {
                int idx = hit - 1000;
                if (idx >= 0 && idx < histShown.Count)
                {
                    RecognitionMatch picked = histShown[idx];
                    CloseOverlay();
                    if (onPlayMatch != null) onPlayMatch(picked);
                }
            }
            else if (tabIdx == 1 && searchBarRect.Contains(e.Location))
            {
                histSearchTb.Focus();
            }
        }

        void ToggleListen()
        {
            if (listening || processing)
            {
                cancelled = true;
                sessionSeq++;
                listening = false;
                processing = false;
                audioLevel = 0f;
                statusText = "Tap to identify music";
                animTimer.Stop();
                Invalidate();
                return;
            }
            StartRecognition();
        }

        void StartRecognition()
        {
            int mySeq = ++sessionSeq;
            cancelled = false;
            match = null;
            errorText = "";
            listening = true;
            processing = false;
            statusText = "Listening...";
            animTimer.Start();
            Invalidate();

            MusicRecognitionService.RecognizeAsync(
                delegate { return cancelled || closing || IsDisposed || sessionSeq != mySeq; },
                delegate(string st)
                {
                    if (closing || IsDisposed) return;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (closing || IsDisposed || sessionSeq != mySeq) return;
                            statusText = st;
                            processing = (st == "Identifying...");
                            listening = !processing;
                            Invalidate();
                        }));
                    }
                    catch { }
                },
                delegate(float lvl)
                {
                    if (closing || IsDisposed) return;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (closing || IsDisposed || sessionSeq != mySeq) return;
                            audioLevel = lvl;
                        }));
                    }
                    catch { }
                },
                delegate(RecognitionMatch found, string err)
                {
                    if (closing || IsDisposed) return;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (closing || IsDisposed || sessionSeq != mySeq) return;
                            listening = false;
                            processing = false;
                            audioLevel = 0f;
                            animTimer.Stop();
                            match = found;
                            errorText = err ?? "";
                            statusText = found != null ? "Match found" : "Tap to identify music";
                            history = MusicRecognitionService.GetHistory();
                            Invalidate();
                        }));
                    }
                    catch { }
                });
        }

        static string BucketName(long ts, long nowUnix)
        {
            long age = Math.Max(0L, nowUnix - ts);
            if (age < 86400L) return "Today";
            if (age < 7L * 86400L) return "Last week";
            return "Earlier";
        }

        static string FormatRecognitionTime(long ts)
        {
            if (ts <= 0) return "";
            DateTime dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts).ToLocalTime();
            if (dt.Date == DateTime.Today) return "Today " + dt.ToString("HH:mm");
            return dt.ToString("MMM d, HH:mm");
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        void LayoutTopHeaderRects(int topH, out int btnSz, out Rectangle backR, out Rectangle histR)
        {
            btnSz = Dimensions.Dp(40);
            int btnY = (topH - btnSz) / 2;
            backR = new Rectangle(Dimensions.Dp(10), btnY, btnSz, btnSz);
            histR = tabIdx == 0 ? new Rectangle(Width - Dimensions.Dp(14) - btnSz, btnY, btnSz, btnSz) : Rectangle.Empty;
        }

        void PaintTopHeader(Graphics g, int pad, int topH)
        {
            int btnSz;
            LayoutTopHeaderRects(topH, out btnSz, out hdrBackBtnRect, out hdrHistoryBtnRect);
            if (hoverId == 1)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(26, Theme.Text)))
                    g.FillEllipse(hb, hdrBackBtnRect);
            }
            float backIco = Dimensions.DpF(22f);
            Ico.Draw(g, IK.Back,
                new RectangleF(hdrBackBtnRect.X + (btnSz - backIco) * 0.5f, hdrBackBtnRect.Y + (btnSz - backIco) * 0.5f, backIco, backIco),
                Theme.Text);

            if (tabIdx == 0)
            {
                int titleX = hdrBackBtnRect.Right + Dimensions.Dp(10);
                Txt.DrawTopBarTitle(g, "Music Recognition", Theme.BigTitle, Theme.Text, titleX, 0f, Math.Max(80, hdrHistoryBtnRect.Left - titleX - Dimensions.Dp(8)), topH);

                Color histFill = (hoverId == 2) ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.14f) : Theme.SecondaryContainer;
                using (SolidBrush hb = new SolidBrush(histFill))
                    g.FillEllipse(hb, hdrHistoryBtnRect);
                float hIco = Dimensions.DpF(20f);
                Ico.Draw(g, IK.History,
                    new RectangleF(hdrHistoryBtnRect.X + (btnSz - hIco) * 0.5f, hdrHistoryBtnRect.Y + (btnSz - hIco) * 0.5f, hIco, hIco),
                    Theme.OnSecondaryContainer);
            }
            else
            {
                int titleX = hdrBackBtnRect.Right + Dimensions.Dp(10);
                Txt.DrawTopBarTitle(g, "History", Theme.BigTitle, Theme.Text, titleX, 0f, Math.Max(80, Width - pad - titleX), topH);
            }
        }

        void PaintMatchCard(Graphics g, int pad, int topH)
        {
            micBtnRect = Rectangle.Empty;
            int cardW = Math.Max(220, Width - pad * 2);
            int cardH = Dimensions.Dp(290);
            int againGap = Dimensions.Dp(18);
            int againH = Dimensions.Dp(36);
            int groupH = cardH + againGap + againH;
            int cardY = Math.Max(topH + Dimensions.Dp(16), topH + Math.Max(0, (Height - topH - groupH) / 2));
            RectangleF cardRf = new RectangleF(pad, cardY, cardW, cardH);
            using (SolidBrush cb = new SolidBrush(Theme.SurfaceContainerHigh))
                Gfx.FillRoundF(g, cardRf, Dimensions.DpF(24f), cb);

            int artSz = Dimensions.Dp(116);
            Rectangle artR = new Rectangle((Width - artSz) / 2, cardY + Dimensions.Dp(20), artSz, artSz);
            Bitmap art = !string.IsNullOrEmpty(match.CoverArtUrl) ? ArtLoader.GetThumb("url:" + match.CoverArtUrl) : null;
            if (art != null)
                Gfx.DrawRoundImage(g, art, artR, Dimensions.Dp(16));
            else
            {
                using (SolidBrush ab = new SolidBrush(Theme.SecondaryContainer))
                    Gfx.FillRoundF(g, new RectangleF(artR.X, artR.Y, artSz, artSz), Dimensions.DpF(16f), ab);
                Ico.Draw(g, IK.Note, new RectangleF(artR.X + artSz * 0.25f, artR.Y + artSz * 0.25f, artSz * 0.5f, artSz * 0.5f), Theme.OnSecondaryContainer);
            }

            Txt.Draw(g, match.Title, Theme.TitleMedium, Theme.Text,
                new RectangleF(pad + Dimensions.Dp(14), artR.Bottom + Dimensions.Dp(14), cardW - Dimensions.Dp(28), Dimensions.Dp(24)), 1);
            Txt.Draw(g, match.Artist, Theme.Body, Theme.Muted,
                new RectangleF(pad + Dimensions.Dp(14), artR.Bottom + Dimensions.Dp(38), cardW - Dimensions.Dp(28), Dimensions.Dp(20)), 1);

            string meta = string.IsNullOrEmpty(match.Album) ? (match.Genre ?? "") : match.Album;
            if (!string.IsNullOrEmpty(match.ReleaseDate))
                meta = string.IsNullOrEmpty(meta) ? match.ReleaseDate : (meta + " \u2022 " + match.ReleaseDate);
            if (!string.IsNullOrEmpty(meta))
                Txt.Draw(g, meta, Theme.Small, Theme.Muted,
                    new RectangleF(pad + Dimensions.Dp(14), artR.Bottom + Dimensions.Dp(58), cardW - Dimensions.Dp(28), Dimensions.Dp(18)), 1);

            int bH = Dimensions.Dp(36);
            int bY = cardY + cardH - bH - Dimensions.Dp(18);
            int halfW = (cardW - Dimensions.Dp(36)) / 2;
            playBtnRect = new Rectangle(pad + Dimensions.Dp(14), bY, halfW, bH);
            searchBtnRect = new Rectangle(playBtnRect.Right + Dimensions.Dp(8), bY, halfW, bH);

            using (SolidBrush pb = new SolidBrush(hoverId == 10 ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.14f) : Theme.Accent))
                Gfx.FillRoundF(g, new RectangleF(playBtnRect.X, playBtnRect.Y, playBtnRect.Width, playBtnRect.Height), bH * 0.5f, pb);
            Txt.Draw(g, !string.IsNullOrEmpty(match.YouTubeVideoId) ? "Play track" : "Find & Play", Theme.BodyBold, Theme.OnAccent,
                new RectangleF(playBtnRect.X, playBtnRect.Y, playBtnRect.Width, playBtnRect.Height), 1);

            using (SolidBrush sb = new SolidBrush(hoverId == 11 ? Theme.PrimaryContainer : Theme.SecondaryContainer))
                Gfx.FillRoundF(g, new RectangleF(searchBtnRect.X, searchBtnRect.Y, searchBtnRect.Width, searchBtnRect.Height), bH * 0.5f, sb);
            Txt.Draw(g, "Search", Theme.BodyBold, Theme.OnSecondaryContainer,
                new RectangleF(searchBtnRect.X, searchBtnRect.Y, searchBtnRect.Width, searchBtnRect.Height), 1);

            againBtnRect = new Rectangle((Width - Dimensions.Dp(150)) / 2, cardY + cardH + againGap, Dimensions.Dp(150), againH);
            using (SolidBrush ag = new SolidBrush(hoverId == 12 ? Theme.SurfaceContainerHighest : Theme.SurfaceContainer))
                Gfx.FillRoundF(g, new RectangleF(againBtnRect.X, againBtnRect.Y, againBtnRect.Width, againBtnRect.Height), Dimensions.DpF(18f), ag);
            Txt.Draw(g, "Listen again", Theme.BodyBold, Theme.Text,
                new RectangleF(againBtnRect.X, againBtnRect.Y, againBtnRect.Width, againBtnRect.Height), 1);
        }

        void PaintBlobCore(Graphics g, float cx, float cy, float baseR, float wobble, float rotDeg, float auraR)
        {
            using (GraphicsPath auraPoly = Gfx.BuildScallopedPolygon(new RectangleF(cx - auraR, cy - auraR, auraR * 2f, auraR * 2f), 9, wobble, rotDeg * 0.6f))
            using (SolidBrush ab = new SolidBrush(Color.FromArgb((listening || processing) ? 38 : 16, Theme.Accent)))
                g.FillPath(ab, auraPoly);

            Color btnCol = (listening || processing)
                ? Theme.Accent
                : (hoverId == 3 ? Theme.PrimaryContainer : Theme.SecondaryContainer);
            Color icoCol = (listening || processing) ? Theme.OnAccent : Theme.OnSecondaryContainer;
            using (GraphicsPath blobPoly = Gfx.BuildScallopedPolygon(new RectangleF(cx - baseR, cy - baseR, baseR * 2f, baseR * 2f), 9, wobble, rotDeg))
            using (SolidBrush mb = new SolidBrush(btnCol))
                g.FillPath(mb, blobPoly);
            float mIco = Dimensions.DpF(48f);
            Ico.Draw(g, listening ? IK.Close : IK.Mic, new RectangleF(cx - mIco * 0.5f, cy - mIco * 0.5f, mIco, mIco), icoCol);
        }

        void PaintListenStatusText(Graphics g, int pad, float waveCy)
        {
            Txt.Draw(g, statusText ?? "Tap to identify music", Theme.TitleMedium, Theme.Text,
                new RectangleF(pad, waveCy + Dimensions.DpF(26f), Width - pad * 2f, Dimensions.DpF(26f)), 1);
            if (!string.IsNullOrEmpty(errorText))
            {
                Txt.Draw(g, errorText, Theme.Small, Theme.Error,
                    new RectangleF(pad, waveCy + Dimensions.DpF(56f), Width - pad * 2f, Dimensions.DpF(40f)), 1);
            }
            else
            {
                Txt.Draw(g, listening ? "Listening to microphone (tap to stop)" : "Hold near a speaker or play music nearby",
                    Theme.Small, Theme.Muted,
                    new RectangleF(pad, waveCy + Dimensions.DpF(56f), Width - pad * 2f, Dimensions.DpF(24f)), 1);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);

            GraphicsState st = null;
            if (enterAnim < 0.999f)
            {
                st = g.Save();
                g.TranslateTransform(0f, (1f - enterAnim) * 14f);
            }

            int pad = Dimensions.GridScreenPadding;
            int topH = Dimensions.TopAppBarHeight;
            PaintTopHeader(g, pad, topH);

            if (tabIdx == 0)
            {
                PaintListenTab(g, pad, topH);
            }
            else
            {
                PaintHistoryTab(g, pad, topH);
            }

            if (st != null)
            {
                g.Restore(st);
                int fadeA = Math.Max(0, Math.Min(255, (int)Math.Round(225f * (1f - enterAnim))));
                if (fadeA > 0)
                {
                    using (SolidBrush fadeB = new SolidBrush(Color.FromArgb(fadeA, Theme.Bg)))
                        g.FillRectangle(fadeB, ClientRectangle);
                }
            }
        }

        void PaintListenTab(Graphics g, int pad, int topH)
        {
            micBtnRect = Rectangle.Empty;
            playBtnRect = Rectangle.Empty;
            searchBtnRect = Rectangle.Empty;
            againBtnRect = Rectangle.Empty;

            if (match != null)
            {
                PaintMatchCard(g, pad, topH);
                return;
            }

            float cx = Width * 0.5f;
            float bodyH = Math.Max(260f, Height - topH);
            float cy = topH + Math.Max(Dimensions.DpF(130f), bodyH * 0.36f);
            float baseR = Dimensions.DpF(82f);

            // 180dp morphing organic scalloped blob + pulse aura
            float wobble = (listening || processing) ? (0.065f + audioLevel * 0.045f + 0.02f * (float)Math.Sin(pulsePhase * 4f)) : 0.055f;
            float rotDeg = (listening || processing) ? (pulsePhase * 28f) : 0f;
            float auraR = baseR + Dimensions.DpF(18f) + ((listening || processing) ? (audioLevel * Dimensions.DpF(22f) + 8f * (float)Math.Sin(pulsePhase * 3.5f)) : 0f);
            micBtnRect = new Rectangle((int)(cx - baseR), (int)(cy - baseR), (int)(baseR * 2f), (int)(baseR * 2f));
            PaintBlobCore(g, cx, cy, baseR, wobble, rotDeg, auraR);

            // 21-bar live audio waveform
            int bars = 21;
            float barW = Dimensions.DpF(4f);
            float barGap = Dimensions.DpF(4f);
            float waveTotalW = bars * barW + (bars - 1) * barGap;
            float waveX = cx - waveTotalW * 0.5f;
            float waveCy = cy + baseR + Dimensions.DpF(34f);
            for (int b = 0; b < bars; b++)
            {
                float normDist = Math.Abs(b - 10) / 10f;
                float env = 1f - normDist * 0.55f;
                float osc = (listening || processing)
                    ? (0.28f + 0.72f * (float)Math.Abs(Math.Sin(pulsePhase * 6.5f + b * 0.55f)) * Math.Max(0.25f, audioLevel + 0.35f))
                    : 0.14f;
                float bh = Dimensions.DpF(6f) + Dimensions.DpF(24f) * env * osc;
                using (SolidBrush wb = new SolidBrush((listening || processing) ? Theme.Accent : Theme.SurfaceContainerHighest))
                    Gfx.FillRoundF(g, new RectangleF(waveX + b * (barW + barGap), waveCy - bh * 0.5f, barW, bh), barW * 0.5f, wb);
            }

            PaintListenStatusText(g, pad, waveCy);
        }

        void PaintHistoryTab(Graphics g, int pad, int topH)
        {
            histRowRects.Clear();
            histDelRects.Clear();
            histShown.Clear();
            clearHistRect = Rectangle.Empty;

            LayoutHistorySearchBox();
            using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainerHighest))
                Gfx.FillRoundF(g, new RectangleF(searchBarRect.X, searchBarRect.Y, searchBarRect.Width, searchBarRect.Height), searchBarRect.Height * 0.5f, sb);
            float srIco = Dimensions.DpF(18f);
            Ico.Draw(g, IK.Search, new RectangleF(searchBarRect.X + Dimensions.Dp(15), searchBarRect.Y + (searchBarRect.Height - srIco) * 0.5f, srIco, srIco),
                histSearchTb.Focused ? Theme.Accent : Theme.Muted);
            if (!clearSearchRect.IsEmpty)
            {
                if (hoverId == 21)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(26, Theme.Text)))
                        g.FillEllipse(hb, clearSearchRect);
                }
                float clIco = Dimensions.DpF(15f);
                Ico.Draw(g, IK.Close,
                    new RectangleF(clearSearchRect.X + (clearSearchRect.Width - clIco) * 0.5f, clearSearchRect.Y + (clearSearchRect.Height - clIco) * 0.5f, clIco, clIco),
                    hoverId == 21 ? Theme.Text : Theme.Muted);
            }

            for (int i = 0; i < history.Count; i++)
            {
                RecognitionMatch m = history[i];
                if (!string.IsNullOrEmpty(histQuery))
                {
                    bool hitT = !string.IsNullOrEmpty(m.Title) && m.Title.IndexOf(histQuery, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool hitA = !string.IsNullOrEmpty(m.Artist) && m.Artist.IndexOf(histQuery, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hitT && !hitA) continue;
                }
                histShown.Add(m);
            }

            int bodyTop = searchBarRect.Bottom + Dimensions.Dp(12);
            if (histShown.Count == 0)
            {
                int msgY = bodyTop + Math.Max(Dimensions.Dp(60), (Height - bodyTop) / 3);
                Txt.Draw(g, history.Count == 0 ? "No recognized songs yet" : "No matching history", Theme.TitleMedium, Theme.Text,
                    new RectangleF(pad, msgY, Width - pad * 2, Dimensions.Dp(26)), 1);
                Txt.Draw(g, history.Count == 0 ? "Tap Listen to identify tracks playing around you." : "Try a different search query.", Theme.Small, Theme.Muted,
                    new RectangleF(pad, msgY + Dimensions.Dp(28), Width - pad * 2, Dimensions.Dp(36)), 1);
                contentH = 0;
                return;
            }

            GraphicsState clip = g.Save();
            g.SetClip(new Rectangle(0, bodyTop, Width, Math.Max(40, Height - bodyTop)));

            long nowUnix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            int y = bodyTop - scrollY;
            string lastBucket = null;
            int rowH = Dimensions.Dp(72);
            int artSz = Dimensions.Dp(56);
            int rowW = Width - pad * 2;

            for (int i = 0; i < histShown.Count; i++)
            {
                RecognitionMatch m = histShown[i];
                string bucket = BucketName(m.Timestamp, nowUnix);
                if (bucket != lastBucket)
                {
                    lastBucket = bucket;
                    Txt.Draw(g, bucket, Theme.SmallBold, Theme.Accent,
                        new RectangleF(pad, y + Dimensions.Dp(6), rowW, Dimensions.Dp(18)), 0);
                    y += Dimensions.Dp(28);
                }

                Rectangle rr = new Rectangle(pad, y, rowW, rowH - Dimensions.Dp(4));
                histRowRects.Add(rr);
                bool hot = hoverId == 1000 + i;
                bool isFirstInBucket = (i == 0) || (BucketName(histShown[i - 1].Timestamp, nowUnix) != bucket);
                bool isLastInBucket = (i + 1 >= histShown.Count) || (BucketName(histShown[i + 1].Timestamp, nowUnix) != bucket);
                M3Cards.DrawSegmentedItem(g, new RectangleF(rr.X, rr.Y, rr.Width, rr.Height), isFirstInBucket, isLastInBucket,
                    Dimensions.DpF(20f), Dimensions.DpF(5f), Theme.CardFill(hot), 0f);

                Rectangle artR = new Rectangle(rr.X + Dimensions.Dp(8), rr.Y + (rr.Height - artSz) / 2, artSz, artSz);
                Bitmap art = !string.IsNullOrEmpty(m.CoverArtUrl) ? ArtLoader.GetThumb("url:" + m.CoverArtUrl) : null;
                if (art != null)
                    Gfx.DrawRoundImage(g, art, artR, Dimensions.Dp(10));
                else
                {
                    using (SolidBrush ab = new SolidBrush(Theme.SecondaryContainer))
                        Gfx.FillRoundF(g, new RectangleF(artR.X, artR.Y, artSz, artSz), Dimensions.DpF(10f), ab);
                    Ico.Draw(g, IK.Note, new RectangleF(artR.X + artSz * 0.25f, artR.Y + artSz * 0.25f, artSz * 0.5f, artSz * 0.5f), Theme.OnSecondaryContainer);
                }

                Rectangle delR = new Rectangle(rr.Right - Dimensions.Dp(36), rr.Y + (rr.Height - Dimensions.Dp(30)) / 2, Dimensions.Dp(30), Dimensions.Dp(30));
                histDelRects.Add(delR);
                float dIco = Dimensions.DpF(18f);
                Ico.Draw(g, IK.Delete, new RectangleF(delR.X + (delR.Width - dIco) * 0.5f, delR.Y + (delR.Height - dIco) * 0.5f, dIco, dIco),
                    hoverId == 2000 + i ? Theme.Error : Theme.Muted);

                int tx = artR.Right + Dimensions.Dp(12);
                int tw = Math.Max(40, delR.Left - tx - Dimensions.Dp(6));
                Txt.Draw(g, m.Title, Theme.BodyBold, Theme.Text, new RectangleF(tx, rr.Y + Dimensions.Dp(12), tw, Dimensions.Dp(22)), 0);
                string timeStr = FormatRecognitionTime(m.Timestamp);
                string subLine = !string.IsNullOrEmpty(timeStr) ? (m.Artist + " \u2022 " + timeStr) : m.Artist;
                Txt.Draw(g, subLine, Theme.Small, Theme.Muted, new RectangleF(tx, rr.Y + Dimensions.Dp(35), tw, Dimensions.Dp(18)), 0);

                y += rowH;
            }

            clearHistRect = new Rectangle((Width - Dimensions.Dp(120)) / 2, y + Dimensions.Dp(10), Dimensions.Dp(120), Dimensions.Dp(32));
            using (SolidBrush cb = new SolidBrush(hoverId == 20 ? Theme.ErrorContainer : Theme.SurfaceContainer))
                Gfx.FillRoundF(g, new RectangleF(clearHistRect.X, clearHistRect.Y, clearHistRect.Width, clearHistRect.Height), Dimensions.DpF(16f), cb);
            Txt.Draw(g, "Clear all", Theme.SmallBold, hoverId == 20 ? Theme.OnErrorContainer : Theme.Error,
                new RectangleF(clearHistRect.X, clearHistRect.Y, clearHistRect.Width, clearHistRect.Height), 1);
            y += Dimensions.Dp(54);
            contentH = (y + scrollY) - bodyTop;
            g.Restore(clip);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                closing = true;
                cancelled = true;
                sessionSeq++;
                Anim.Cancel(Anim.K(this, "recEnter"));
                DisposeGpuResources();
                if (animTimer != null)
                {
                    animTimer.Stop();
                    animTimer.Dispose();
                }
            }
            base.Dispose(disposing);
        }

        public bool IsOpen { get { return !IsDisposed && Visible; } }

        public bool HandleEscape()
        {
            if (!IsOpen) return false;
            return HandleEscapeKey();
        }

        public void Dismiss()
        {
            if (IsOpen) CloseOverlay();
        }

        public void OnThemeChanged()
        {
            if (Visible) Invalidate();
        }

        public void OnScaleChanged()
        {
            if (Visible) Invalidate();
        }
    }
}
