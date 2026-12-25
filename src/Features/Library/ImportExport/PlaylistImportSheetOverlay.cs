using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Threading;
using System.Windows.Forms;

class PlaylistImportSheetOverlay : SheetOverlayBase
{
    public Func<string, string, string, int, Track> ResolveOnline;
    public Action<string, List<Track>> OnImported;
    public Action<string, List<Track>, List<ImportedSkippedTrack>, int> OnImportedDetailed;

    readonly CueTextBox tbInput;
    Rectangle sheetRect, primaryBtnRect, inputPillRect, tbInputBounds, pasteRect, startBtnRect;
    string activeProvider = "Spotify";
    bool isFileMode = false;
    string pendingFileName = "";
    List<ImportedTrackRow> pendingFileRows = new List<ImportedTrackRow>();
    bool importing = false;
    bool cancelled = false;
    int progressDone = 0;
    int progressTotal = 0;
    string statusText = "";
    int hoverId = -1;
    int lastLayoutW = -1, lastLayoutH = -1, lastLayoutScaleVer = -1;
    bool lastLayoutHasStatus = false;

    public PlaylistImportSheetOverlay()
    {
        tbInput = new CueTextBox();
        tbInput.BorderStyle = BorderStyle.None;
        tbInput.Font = Theme.Body;
        tbInput.PlaceholderColor = Theme.Muted;
        tbInput.Visible = false;
        tbInput.GotFocus += delegate { Invalidate(); };
        tbInput.LostFocus += delegate { Invalidate(); };
        tbInput.TextChanged += delegate { Invalidate(); };
        tbInput.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; TryStartImport(); }
            else if (e.KeyCode == Keys.Escape) { e.Handled = true; e.SuppressKeyPress = true; CloseOverlay(false); }
        };
        Controls.Add(tbInput);
    }

    public void ShowProvider(Control host, string provider)
    {
        activeProvider = string.IsNullOrEmpty(provider) ? "Spotify" : provider;
        isFileMode = false;
        OpenInternal(host);
        try
        {
            if (Clipboard.ContainsText())
            {
                string clip = (Clipboard.GetText() ?? "").Trim();
                string detected = PlaylistUrlImporter.DetectProvider(clip);
                if (!string.IsNullOrEmpty(detected) &&
                    (string.Equals(detected, activeProvider, StringComparison.OrdinalIgnoreCase) ||
                     (activeProvider == "YouTube Music" && detected == "YouTube Music")))
                {
                    tbInput.Text = clip;
                }
            }
        }
        catch { }
    }

    public void ShowFileOrText(Control host)
    {
        activeProvider = "File or text";
        isFileMode = true;
        OpenInternal(host);
    }

    void OpenInternal(Control host)
    {
        CaptureHostBackdrop(host);
        importing = false;
        cancelled = false;
        pendingFileRows = new List<ImportedTrackRow>();
        pendingFileName = "";
        progressDone = 0;
        progressTotal = 0;
        statusText = "";
        tbInput.Enabled = true;
        tbInput.Text = "";
        tbInput.Placeholder = PlaceholderForMode();
        tbInput.Visible = false;
        hoverId = -1;
        lastLayoutW = -1;
        ComputeRects();
        ApplyThemeToInput();
        AnimateSheetOpen("sheet", 0.02f, 230, delegate
        {
            RestoreImportInput();
        });
    }

    void RestoreImportInput()
    {
        if (IsDisposed || closing || sheetDrag.Active) return;
        ComputeRects();
        tbInput.Visible = true;
        Invalidate();
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        cancelled = true;
        importing = false;
        tbInput.Visible = false;
        AnimateSheetClose("sheet", 170, immediate, false, null);
    }

    protected override void Dispose(bool disposing)
    {
        cancelled = true;
        if (disposing)
            Anim.Cancel(Anim.K(this, "sheet"));
        base.Dispose(disposing);
    }

    string SubtitleForMode()
    {
        if (isFileMode) return "Choose a playlist file (CSV, TSV, M3U, JSON) or paste tracks below";
        if (activeProvider == "YouTube Music") return "Open YouTube Music or paste a public YouTube playlist link";
        string art = activeProvider.StartsWith("A", StringComparison.OrdinalIgnoreCase) ? "an " : "a ";
        return "Open " + activeProvider + " or paste " + art + activeProvider + " link";
    }

    string PrimaryButtonLabel()
    {
        if (isFileMode)
            return !string.IsNullOrEmpty(pendingFileName)
                ? (pendingFileName + " (" + pendingFileRows.Count + " tracks)")
                : "Choose CSV, TSV, M3U, JSON or TXT file";
        return "Open " + activeProvider + " in browser";
    }

    string PlaceholderForMode()
    {
        if (isFileMode) return "Paste tracks (Artist - Title, JSON, or links)";
        if (activeProvider == "Spotify") return "Paste Spotify playlist link";
        string art = activeProvider.StartsWith("A", StringComparison.OrdinalIgnoreCase) ? "an " : "a ";
        return "Paste " + art + activeProvider + " link";
    }

    static string ProviderHomeUrl(string provider)
    {
        if (provider == "Spotify") return "https://open.spotify.com/";
        if (provider == "Apple Music") return "https://music.apple.com/";
        if (provider == "YouTube Music") return "https://music.youtube.com/";
        if (provider == "Deezer") return "https://www.deezer.com/";
        if (provider == "Tidal") return "https://listen.tidal.com/";
        if (provider == "Amazon Music") return "https://music.amazon.com/";
        return "https://music.youtube.com/";
    }

    void ApplyThemeToInput()
    {
        Color fill = Theme.SheetBg();
        if (tbInput.BackColor != fill) tbInput.BackColor = fill;
        if (tbInput.ForeColor != Theme.Text) tbInput.ForeColor = Theme.Text;
        tbInput.PlaceholderColor = Theme.Muted;
    }

    void EnsureRects()
    {
        bool hasStatus = importing || !string.IsNullOrEmpty(statusText);
        if (lastLayoutW != Width || lastLayoutH != Height ||
            lastLayoutScaleVer != Dimensions.ScaleVersion ||
            lastLayoutHasStatus != hasStatus)
        {
            ComputeRects();
        }
    }

    void ComputeRects()
    {
        int sw = Math.Min(Width, Dimensions.Dp(480));
        int sx = (Width - sw) / 2;
        bool hasStatus = importing || !string.IsNullOrEmpty(statusText);
        lastLayoutW = Width;
        lastLayoutH = Height;
        lastLayoutScaleVer = Dimensions.ScaleVersion;
        lastLayoutHasStatus = hasStatus;
        int sh = hasStatus ? Dimensions.Dp(384) : Dimensions.Dp(344);
        int sy = Math.Max(Dimensions.Dp(40), Height - sh);
        sheetRect = new Rectangle(sx, sy, sw, Height - sy);

        int pad = Dimensions.Dp(22);
        int curY = sy + Dimensions.Dp(24);
        int cw = sw - pad * 2;

        curY += Dimensions.Dp(66);
        primaryBtnRect = new Rectangle(sx + pad, curY, cw, Dimensions.Dp(44));

        curY += Dimensions.Dp(44) + Dimensions.Dp(34);
        inputPillRect = new Rectangle(sx + pad, curY, cw, Dimensions.Dp(48));

        int pasteW = Dimensions.Dp(60);
        pasteRect = new Rectangle(inputPillRect.Right - pasteW - Dimensions.Dp(8), inputPillRect.Y + Dimensions.Dp(6), pasteW, inputPillRect.Height - Dimensions.Dp(12));

        int inH = Math.Max(14, tbInput.PreferredHeight);
        int inY = inputPillRect.Y + (inputPillRect.Height - inH) / 2;
        int inX = inputPillRect.X + Dimensions.Dp(18);
        int inW = Math.Max(60, pasteRect.Left - inX - Dimensions.Dp(6));
        tbInputBounds = new Rectangle(inX, inY, inW, inH);
        if (tbInput.Bounds != tbInputBounds)
            tbInput.SetBounds(inX, inY, inW, inH);

        curY = inputPillRect.Bottom + Dimensions.Dp(14);
        if (hasStatus) curY += Dimensions.Dp(38);
        startBtnRect = new Rectangle(sx + pad, curY, cw, Dimensions.Dp(46));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects();
    }

    bool CanStartImport()
    {
        if (importing) return false;
        return pendingFileRows.Count > 0 || !string.IsNullOrWhiteSpace(tbInput.Text);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (MoveSheetDrag(e, delegate { tbInput.Visible = false; }, null))
        {
            base.OnMouseMove(e);
            return;
        }
        if (closing) return;
        int next = -1;
        if (!importing && primaryBtnRect.Contains(e.Location)) next = 1;
        else if (!importing && pasteRect.Contains(e.Location)) next = 2;
        else if (CanStartImport() && startBtnRect.Contains(e.Location)) next = 3;
        bool overHandle = SheetDragDismiss.IsInHandleZone(sheetRect, e.Location);
        Cursor nextCur = (next >= 0 || (!importing && inputPillRect.Contains(e.Location))) ? AppCursors.Hand
            : (overHandle ? AppCursors.Grab : AppCursors.Default);
        if (Cursor != nextCur) Cursor = nextCur;
        if (next != hoverId) { hoverId = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (!sheetRect.Contains(e.Location))
        {
            CloseOverlay(false);
            return;
        }
        if (SheetDragDismiss.IsInHandleZone(sheetRect, e.Location))
        {
            tbInput.Visible = false;
            BeginSheetDrag("sheet", e.Y, sheetRect.Height, RestoreImportInput);
            return;
        }
        if (importing) return;
        if (primaryBtnRect.Contains(e.Location))
        {
            if (isFileMode) PickImportFile();
            else
            {
                try { Process.Start(ProviderHomeUrl(activeProvider)); } catch { }
            }
            return;
        }
        if (pasteRect.Contains(e.Location))
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    tbInput.Text = (Clipboard.GetText() ?? "").Trim();
                    tbInput.Focus();
                    tbInput.SelectionStart = tbInput.Text.Length;
                }
            }
            catch { }
            return;
        }
        if (inputPillRect.Contains(e.Location))
        {
            tbInput.Focus();
            return;
        }
        if (startBtnRect.Contains(e.Location) && CanStartImport())
        {
            TryStartImport();
            return;
        }
        BeginPendingSheetDrag("sheet", e.Y, sheetRect.Height, RestoreImportInput);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (EndSheetDrag())
        {
            base.OnMouseUp(e);
            return;
        }
        base.OnMouseUp(e);
    }

    void PickImportFile()
    {
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Select Playlist File";
            ofd.Filter = "Playlist files (*.csv;*.tsv;*.m3u;*.m3u8;*.json;*.txt)|*.csv;*.tsv;*.m3u;*.m3u8;*.json;*.txt|All files (*.*)|*.*";
            if (ofd.ShowDialog(FindForm()) != DialogResult.OK) return;
            try
            {
                string ext = (Path.GetExtension(ofd.FileName) ?? "").ToLowerInvariant();
                List<ImportedTrackRow> parsed;
                if (ext == ".csv" || ext == ".tsv")
                {
                    List<string[]> csvRows = ext == ".tsv"
                        ? PlaylistFileParser.ParseTsvFile(ofd.FileName)
                        : PlaylistFileParser.ParseCsvFile(ofd.FileName);
                    if (csvRows.Count == 0)
                    {
                        statusText = "Selected file is empty.";
                        ComputeRects();
                        Invalidate();
                        return;
                    }
                    CsvColumnMapping map;
                    if (!CsvColumnMappingDialog.Show(FindForm(), csvRows, out map)) return;
                    parsed = PlaylistFileParser.ExtractCsvTracks(csvRows, map);
                }
                else if (ext == ".json")
                    parsed = PlaylistFileParser.ParseJsonFile(ofd.FileName);
                else if (ext == ".txt")
                    parsed = PlaylistFileParser.ParsePlainText(File.ReadAllText(ofd.FileName));
                else
                    parsed = PlaylistFileParser.ParseM3uFile(ofd.FileName);

                pendingFileRows = parsed ?? new List<ImportedTrackRow>();
                pendingFileName = Path.GetFileNameWithoutExtension(ofd.FileName);
                statusText = pendingFileRows.Count > 0 ? ("Loaded " + pendingFileRows.Count + " tracks from file.") : "No tracks found in file.";
                ComputeRects();
                Invalidate();
            }
            catch (Exception ex)
            {
                statusText = "Could not read file: " + ex.Message;
                ComputeRects();
                Invalidate();
            }
        }
    }

    void TryStartImport()
    {
        if (!CanStartImport()) return;
        importing = true;
        cancelled = false;
        tbInput.Enabled = false;
        progressDone = 0;
        progressTotal = 0;
        statusText = isFileMode ? "Preparing tracks..." : ("Fetching from " + activeProvider + "...");
        ComputeRects();
        Invalidate();

        string rawText = (tbInput.Text ?? "").Trim();
        List<ImportedTrackRow> fileSnap = new List<ImportedTrackRow>(pendingFileRows);
        string filePlName = !string.IsNullOrEmpty(pendingFileName) ? pendingFileName : "Imported Playlist";
        string providerSnap = activeProvider;
        bool fileModeSnap = isFileMode;
        Func<string, string, string, int, Track> resolve = ResolveOnline;

        ThreadPool.QueueUserWorkItem(delegate
        {
            List<ImportedTrackRow> work = null;
            string finalName = filePlName;
            string err = "";
            int sourceUnavailable = 0;

            if (fileModeSnap)
            {
                if (fileSnap.Count > 0) work = fileSnap;
                else if (!string.IsNullOrEmpty(rawText))
                {
                    if (rawText.StartsWith("[") || rawText.StartsWith("{"))
                        work = PlaylistFileParser.ParseJsonText(rawText);
                    else if (rawText.IndexOf("#EXTINF:", StringComparison.OrdinalIgnoreCase) >= 0)
                        work = PlaylistFileParser.ParseM3uText(rawText);
                    else
                        work = PlaylistFileParser.ParsePlainText(rawText);
                    finalName = "Pasted Playlist";
                }
                if (work == null || work.Count == 0) err = "No tracks found to import.";
            }
            else
            {
                ImportedPlaylistResult fetched = PlaylistUrlImporter.ImportFromProvider(providerSnap, rawText);
                if (fetched != null) sourceUnavailable = fetched.SkippedUnavailable;
                if (fetched == null || fetched.Tracks.Count == 0)
                    err = (fetched != null && !string.IsNullOrEmpty(fetched.Error)) ? fetched.Error : ("No tracks found from " + providerSnap + ".");
                else
                {
                    work = fetched.Tracks;
                    finalName = !string.IsNullOrEmpty(fetched.Title) ? fetched.Title : (providerSnap + " Import");
                }
            }

            if (cancelled || IsDisposed) return;

            if (!string.IsNullOrEmpty(err) || work == null || work.Count == 0)
            {
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || cancelled) return;
                        importing = false;
                        tbInput.Enabled = true;
                        statusText = string.IsNullOrEmpty(err) ? "No tracks found." : err;
                        ComputeRects();
                        Invalidate();
                    }));
                }
                catch { }
                return;
            }

            int total = work.Count;
            Track[] resolvedArr = new Track[total];
            int nextIdx = -1;
            int doneCount = 0;
            int lastUiTick = 0;
            object progressLock = new object();
            int workerCount = Math.Min(4, total);
            int remainingWorkers = workerCount;
            using (ManualResetEvent doneEvent = new ManualResetEvent(false))
            {
                for (int w = 0; w < workerCount; w++)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            while (!cancelled && !IsDisposed)
                            {
                                int idx = Interlocked.Increment(ref nextIdx);
                                if (idx >= total) break;
                                ImportedTrackRow row = work[idx];
                                Track tr = PlaylistImportDialog.ResolveImportedRow(row, resolve);
                                resolvedArr[idx] = tr;

                                int completedNow = Interlocked.Increment(ref doneCount);
                                bool shouldNotify = false;
                                int nowTick = Environment.TickCount;
                                lock (progressLock)
                                {
                                    if (completedNow == 1 || completedNow == total || unchecked(nowTick - lastUiTick) >= 80)
                                    {
                                        lastUiTick = nowTick;
                                        shouldNotify = true;
                                    }
                                }
                                if (shouldNotify && !cancelled && !IsDisposed)
                                {
                                    string capTitle = string.IsNullOrEmpty(row.Title) ? row.Url : row.Title;
                                    int capDone = completedNow;
                                    try
                                    {
                                        BeginInvoke(new Action(delegate
                                        {
                                            if (IsDisposed || cancelled) return;
                                            bool firstProgress = progressTotal == 0;
                                            progressDone = capDone;
                                            progressTotal = total;
                                            statusText = "Matching " + capDone + " / " + total + ": " + capTitle;
                                            if (firstProgress)
                                            {
                                                Invalidate();
                                            }
                                            else
                                            {
                                                Invalidate(new Rectangle(sheetRect.X + 2, inputPillRect.Bottom, Math.Max(1, sheetRect.Width - 4), Math.Max(1, startBtnRect.Top - inputPillRect.Bottom)));
                                            }
                                        }));
                                    }
                                    catch { }
                                }
                            }
                        }
                        finally
                        {
                            if (Interlocked.Decrement(ref remainingWorkers) == 0)
                            {
                                try { doneEvent.Set(); } catch { }
                            }
                        }
                    });
                }
                while (!doneEvent.WaitOne(120))
                {
                    if (cancelled || IsDisposed) break;
                }
            }

            if (cancelled || IsDisposed) return;

            List<Track> matched = new List<Track>(total);
            List<ImportedSkippedTrack> unmatched = new List<ImportedSkippedTrack>();
            for (int i = 0; i < total; i++)
            {
                if (resolvedArr[i] != null)
                {
                    matched.Add(resolvedArr[i]);
                }
                else
                {
                    ImportedTrackRow missed = work[i];
                    string title = missed != null ? (missed.Title ?? "").Trim() : "";
                    string artist = missed != null ? (missed.Artist ?? "").Trim() : "";
                    string url = missed != null ? (missed.Url ?? "").Trim() : "";
                    string label = !string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(artist)
                        ? (title + " \u2014 " + artist)
                        : (!string.IsNullOrEmpty(title) ? title : (!string.IsNullOrEmpty(url) ? url : "Unknown track"));
                    unmatched.Add(new ImportedSkippedTrack
                    {
                        Label = label,
                        Reason = "Not found on YouTube Music"
                    });
                }
            }
            if (sourceUnavailable > 0)
            {
                unmatched.Add(new ImportedSkippedTrack
                {
                    Label = sourceUnavailable + (sourceUnavailable == 1 ? " unavailable track" : " unavailable tracks"),
                    Reason = "Missing metadata in source playlist"
                });
            }
            int sourceTotal = total + sourceUnavailable;

            if (cancelled || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || cancelled) return;
                    importing = false;
                    tbInput.Enabled = true;
                    if (matched.Count == 0)
                    {
                        statusText = "Could not match any tracks on YouTube Music.";
                        ComputeRects();
                        Invalidate();
                        return;
                    }
                    CloseOverlay(false);
                    if (OnImportedDetailed != null) OnImportedDetailed(finalName, matched, unmatched, sourceTotal);
                    else if (OnImported != null) OnImported(finalName, matched);
                }));
            }
            catch { }
        });
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        EnsureRects();
        ApplyThemeToInput();
        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        int slideY = (int)Math.Round((1f - t) * sheetRect.Height);
        dimAlpha = M3BottomSheets.ScrimAlpha(t);
        settledBounds = new Rectangle(sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height + 1);
        drawBounds = new Rectangle(sheetRect.X, sheetRect.Y + slideY, sheetRect.Width, sheetRect.Height + 1);
        sheetOpacity = 1f;
        contentSig = string.Concat(
            Width.ToString(), "x", Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.LightMode ? "1" : "0", "|", Theme.Accent.ToArgb().ToString(), "|", Theme.SurfaceContainerLow.ToArgb().ToString(), "|",
            activeProvider ?? "", "|", isFileMode ? "1" : "0", "|", importing ? "1" : "0", "|",
            hoverId.ToString(), "|", progressDone.ToString(), "/", progressTotal.ToString(), "|",
            statusText ?? "", "|", tbInput.Text ?? "");
        return settledBounds.Width > 1 && settledBounds.Height > 1;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintSheetBody(g);
    }

    void PaintSheetBody(Graphics g)
    {
        RectangleF srf = new RectangleF(sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height + 1f);
        M3BottomSheets.DrawSheet(g, srf, true, true);

        int pad = Dimensions.Dp(22);
        Txt.Draw(g, activeProvider, Theme.PxFont("Segoe UI Semibold", 17f), Theme.Text,
            new RectangleF(sheetRect.X + pad, sheetRect.Y + Dimensions.Dp(22), sheetRect.Width - pad * 2, Dimensions.Dp(32)), 0);

        Txt.Draw(g, SubtitleForMode(), Theme.Small, Theme.Muted,
            new RectangleF(sheetRect.X + pad, sheetRect.Y + Dimensions.Dp(58), sheetRect.Width - pad * 2, Dimensions.Dp(20)), 0);

        Color priBg = (hoverId == 1 && !importing) ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.12f) : Theme.Accent;
        using (SolidBrush pb = new SolidBrush(priBg))
            Gfx.FillRoundF(g, new RectangleF(primaryBtnRect.X, primaryBtnRect.Y, primaryBtnRect.Width, primaryBtnRect.Height), primaryBtnRect.Height * 0.5f, pb);
        Txt.Draw(g, PrimaryButtonLabel(), Theme.BodyBold, Theme.OnAccent, primaryBtnRect, 1);

        int divY = primaryBtnRect.Bottom + Dimensions.Dp(17);
        int orW = Dimensions.Dp(28);
        int orX = sheetRect.X + (sheetRect.Width - orW) / 2;
        using (Pen dp = new Pen(Color.FromArgb(95, Theme.OutlineVariant), 1f))
        {
            g.DrawLine(dp, primaryBtnRect.Left, divY, orX - Dimensions.Dp(10), divY);
            g.DrawLine(dp, orX + orW + Dimensions.Dp(10), divY, primaryBtnRect.Right, divY);
        }
        Txt.Draw(g, "or", Theme.Small, Theme.Muted, new RectangleF(orX, divY - Dimensions.Dp(10), orW, Dimensions.Dp(20)), 1);

        RectangleF inRf = new RectangleF(inputPillRect.X, inputPillRect.Y, inputPillRect.Width, inputPillRect.Height);
        using (Pen ip = new Pen(tbInput.Focused ? Theme.Accent : Theme.OutlineVariant, tbInput.Focused ? 1.5f : 1f))
        using (GraphicsPath igp = Gfx.RoundF(inRf, inputPillRect.Height * 0.5f))
            g.DrawPath(ip, igp);

        if (hoverId == 2 && !importing)
        {
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(24, Theme.Accent)))
                Gfx.FillRoundF(g, new RectangleF(pasteRect.X, pasteRect.Y, pasteRect.Width, pasteRect.Height), pasteRect.Height * 0.5f, pb);
        }
        Txt.Draw(g, "Paste", Theme.BodyBold, importing ? Theme.Muted : Theme.Accent, pasteRect, 1);

        if (importing || !string.IsNullOrEmpty(statusText))
        {
            int stY = inputPillRect.Bottom + Dimensions.Dp(12);
            int barH = Dimensions.Dp(5);
            RectangleF trackRf = new RectangleF(inputPillRect.X, stY, inputPillRect.Width, barH);
            using (SolidBrush tb = new SolidBrush(Theme.SurfaceContainerHighest))
                Gfx.FillRoundF(g, trackRf, barH * 0.5f, tb);
            if (importing && progressTotal > 0)
            {
                float frac = Math.Max(0.06f, Math.Min(1f, (float)(progressDone + 1) / progressTotal));
                using (SolidBrush fb = new SolidBrush(Theme.Accent))
                    Gfx.FillRoundF(g, new RectangleF(trackRf.X, trackRf.Y, Math.Max(Dimensions.DpF(12f), trackRf.Width * frac), barH), barH * 0.5f, fb);
            }
            Txt.Draw(g, statusText, Theme.Small, Theme.Muted,
                new RectangleF(inputPillRect.X, stY + Dimensions.Dp(9), inputPillRect.Width, Dimensions.Dp(18)), 0);
        }

        bool ready = CanStartImport();
        Color stFill = ready
            ? (hoverId == 3 ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.12f) : Theme.Accent)
            : Theme.SurfaceContainerHighest;
        Color stFg = ready ? Theme.OnAccent : Color.FromArgb(120, Theme.Muted);
        using (SolidBrush sb = new SolidBrush(stFill))
            Gfx.FillRoundF(g, new RectangleF(startBtnRect.X, startBtnRect.Y, startBtnRect.Width, startBtnRect.Height), startBtnRect.Height * 0.5f, sb);
        Txt.Draw(g, importing ? "Importing..." : "Start import", Theme.BodyBold, stFg, startBtnRect, 1);

        if (!tbInput.Visible)
        {
            string disp = string.IsNullOrEmpty(tbInput.Text) ? PlaceholderForMode() : tbInput.Text;
            Color dispCol = string.IsNullOrEmpty(tbInput.Text) ? Theme.Muted : Theme.Text;
            Txt.Draw(g, disp, Theme.Body, dispCol,
                new RectangleF(tbInputBounds.X, tbInputBounds.Y, Math.Max(1, tbInputBounds.Width), tbInputBounds.Height), 0);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        EnsureRects();
        ApplyThemeToInput();

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        int slideY = (int)Math.Round((1f - t) * sheetRect.Height);
        float topRad = M3BottomSheets.TopCornerRadiusPx;
        Rectangle clip = e.ClipRectangle;
        bool clipInsideSheet = t >= 0.999f && !clip.IsEmpty &&
            clip.Left >= sheetRect.X + 2 && clip.Right <= sheetRect.Right - 2 &&
            clip.Top >= sheetRect.Y + (int)Math.Ceiling(topRad);

        if (clipInsideSheet)
        {
            using (SolidBrush sb = new SolidBrush(Theme.SheetBg()))
                g.FillRectangle(sb, clip);
        }
        else
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            if (bgSnap != null) g.DrawImageUnscaled(bgSnap, 0, 0);
            else g.Clear(Theme.Bg);
            g.CompositingMode = CompositingMode.SourceOver;

            Rectangle scrimRect = ClientRectangle;
            if (sheetRect.Width >= Width)
            {
                int visH = Math.Min(Height, sheetRect.Y + slideY + (int)Math.Ceiling(topRad) + 2);
                scrimRect = new Rectangle(0, 0, Width, Math.Max(0, visH));
            }
            if (scrimRect.Width > 0 && scrimRect.Height > 0)
            {
                using (SolidBrush scrim = new SolidBrush(Color.FromArgb(M3BottomSheets.ScrimAlpha(t), 0, 0, 0)))
                    g.FillRectangle(scrim, scrimRect);
            }
        }

        GraphicsState gs = g.Save();
        if (slideY != 0) g.TranslateTransform(0f, slideY);
        if (clipInsideSheet)
        {
            RectangleF srf = new RectangleF(sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height + 1f);
            // Header/body repaint only; outer frame skipped when clipping inside settled sheet
            using (SolidBrush sb = new SolidBrush(Theme.SheetBg()))
                g.FillRectangle(sb, srf);
        }
        PaintSheetBody(g);
        g.Restore(gs);
    }
}
