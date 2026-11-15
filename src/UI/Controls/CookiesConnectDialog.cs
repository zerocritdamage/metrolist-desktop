using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// ===============================================================
//  Minimal Material 3 Zero-Extension Session Connect & Channel Picker
//  - Opens music.youtube.com in the user's real browser (no WebView, no extension).
//  - Accepts Chrome DevTools F12 Copy request headers / Copy as cURL / Copy as fetch,
//    Netscape cookies.txt, Cookie-Editor JSON, or drag-drop / Browse.
// ===============================================================
class CookiesConnectDialog : Form
{
    readonly bool _channelPickerOnly;
    BrowserSessionService.CookiesImportCandidateResult _pendingPrep;

    Label _lblTitle;
    Label _lblSub;
    Panel _inputCard;
    TextBox _txtCookies;
    Label _lblPlaceholder;
    Label _lblStatus;
    Panel _channelList;
    LinkLabel _lnkOpenYtm;
    LinkLabel _lnkBrowse;
    LinkLabel _lnkPopup;
    Button _btnCancel;
    Button _btnConnect;

    bool _busy = false;
    bool _closing = false;
    string _lastAutoClip = "";

    public bool Connected { get; private set; }
    public bool RequestedIsolatedPopup { get; private set; }

    public CookiesConnectDialog(bool openBrowserOnLoad)
        : this(openBrowserOnLoad, null)
    {
    }

    public CookiesConnectDialog(BrowserSessionService.CookiesImportCandidateResult preloadedMultipleChannels)
        : this(false, preloadedMultipleChannels)
    {
    }

    CookiesConnectDialog(bool openBrowserOnLoad, BrowserSessionService.CookiesImportCandidateResult preloaded)
    {
        _pendingPrep = preloaded;
        _channelPickerOnly = preloaded != null && preloaded.Ok && preloaded.Accounts != null && preloaded.Accounts.Count > 1;

        Text = _channelPickerOnly ? "Choose YouTube Channel" : "Login";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(432, 286);
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);
        AllowDrop = true;
        KeyPreview = true;

        BuildLayout();

        if (_channelPickerOnly)
        {
            ShowAccountPicker(_pendingPrep);
        }
        else if (openBrowserOnLoad)
        {
            if (!HasClipboardYouTubeCookies())
                OpenYouTubeMusicInBrowser();
        }
    }

    void BuildLayout()
    {
        _lblTitle = new Label
        {
            Location = new Point(22, 16),
            Size = new Size(388, 26),
            Font = new Font("Segoe UI Semibold", 13.5f),
            ForeColor = Theme.Text,
            Text = "Connect Browser Session"
        };

        _lblSub = new Label
        {
            Location = new Point(22, 44),
            Size = new Size(388, 34),
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = Theme.Muted,
            Text = "In YouTube Music: F12 -> Network -> Copy request headers (or cURL).\r\nThen switch back here (or paste / drop cookies.txt)."
        };

        _inputCard = new Panel
        {
            Location = new Point(22, 84),
            Size = new Size(388, 116),
            BackColor = Theme.SurfaceHigh,
            Padding = new Padding(10)
        };
        _inputCard.Paint += delegate(object s, PaintEventArgs e)
        {
            using (Pen p = new Pen(Theme.Border, 1))
                e.Graphics.DrawRectangle(p, 0, 0, _inputCard.Width - 1, _inputCard.Height - 1);
        };

        _txtCookies = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Theme.SurfaceHigh,
            ForeColor = Theme.Text,
            Font = new Font("Consolas", 9f),
            AllowDrop = true
        };
        _txtCookies.TextChanged += delegate
        {
            bool empty = string.IsNullOrEmpty(_txtCookies.Text);
            if (_lblPlaceholder != null) _lblPlaceholder.Visible = empty;
            if (_btnConnect != null && !_busy) _btnConnect.Text = empty ? "Paste & Connect" : "Connect";
        };

        _lblPlaceholder = new Label
        {
            Location = new Point(12, 10),
            Size = new Size(364, 24),
            BackColor = Theme.SurfaceHigh,
            ForeColor = Theme.Muted,
            Font = new Font("Segoe UI", 9f),
            Text = "Paste request headers, cURL, or cookies.txt here...",
            Cursor = Cursors.IBeam
        };
        _lblPlaceholder.Click += delegate { _txtCookies.Focus(); };

        _inputCard.Controls.Add(_txtCookies);
        _inputCard.Controls.Add(_lblPlaceholder);
        _lblPlaceholder.BringToFront();

        _channelList = new Panel
        {
            Location = new Point(22, 84),
            Size = new Size(388, 142),
            AutoScroll = true,
            BackColor = Theme.Surface,
            Visible = false
        };

        _lblStatus = new Label
        {
            Location = new Point(22, 205),
            Size = new Size(388, 20),
            Font = new Font("Segoe UI", 8.6f),
            ForeColor = Theme.Muted,
            Text = ""
        };

        _lnkOpenYtm = new LinkLabel
        {
            Location = new Point(22, 242),
            Size = new Size(60, 20),
            Font = new Font("Segoe UI", 8.4f),
            LinkColor = Theme.Muted,
            ActiveLinkColor = Theme.Accent,
            VisitedLinkColor = Theme.Muted,
            Text = "YT Music"
        };
        _lnkOpenYtm.LinkClicked += delegate
        {
            OpenYouTubeMusicInBrowser();
            SetStatus("Opened music.youtube.com in your browser.", false);
        };

        _lnkBrowse = new LinkLabel
        {
            Location = new Point(84, 242),
            Size = new Size(56, 20),
            Font = new Font("Segoe UI", 8.4f),
            LinkColor = Theme.Muted,
            ActiveLinkColor = Theme.Accent,
            VisitedLinkColor = Theme.Muted,
            Text = "Browse..."
        };
        _lnkBrowse.LinkClicked += delegate { BrowseCookiesFile(); };

        _lnkPopup = new LinkLabel
        {
            Location = new Point(142, 242),
            Size = new Size(74, 20),
            Font = new Font("Segoe UI", 8.4f),
            LinkColor = Theme.Muted,
            ActiveLinkColor = Theme.Accent,
            VisitedLinkColor = Theme.Muted,
            Text = "Popup login"
        };
        _lnkPopup.LinkClicked += delegate
        {
            RequestedIsolatedPopup = true;
            DialogResult = DialogResult.Retry;
            Close();
        };

        _btnCancel = MakePillButton("Cancel", false, 222, 70);
        _btnCancel.Top = 235;
        _btnCancel.Click += delegate
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _btnConnect = MakePillButton("Paste & Connect", true, 298, 112);
        _btnConnect.Top = 235;
        _btnConnect.Click += delegate { SubmitBoxOrClipboard(); };

        Controls.Add(_lblTitle);
        Controls.Add(_lblSub);
        Controls.Add(_inputCard);
        Controls.Add(_channelList);
        Controls.Add(_lblStatus);
        Controls.Add(_lnkOpenYtm);
        Controls.Add(_lnkBrowse);
        Controls.Add(_lnkPopup);
        Controls.Add(_btnCancel);
        Controls.Add(_btnConnect);

        Shown += delegate { TryAutoConsumeClipboard(); };
        Activated += delegate { TryAutoConsumeClipboard(); };

        DragEnter += delegate(object s, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        };
        DragDrop += delegate(object s, DragEventArgs e)
        {
            HandleFileDrop(e);
        };
        _txtCookies.DragEnter += delegate(object s, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        };
        _txtCookies.DragDrop += delegate(object s, DragEventArgs e)
        {
            HandleFileDrop(e);
        };

        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
            else if (e.Control && e.KeyCode == Keys.Enter && !_channelPickerOnly && !_busy)
            {
                SubmitBoxOrClipboard();
            }
        };
    }

    Button MakePillButton(string text, bool primary, int x, int width)
    {
        Button b = new Button
        {
            Location = new Point(x, 0),
            Size = new Size(width, 32),
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI Semibold", 8.9f),
            Text = text,
            BackColor = primary ? Theme.Accent : Theme.SurfaceHigh,
            ForeColor = primary ? Theme.OnAccent : Theme.Text
        };
        b.FlatAppearance.BorderSize = primary ? 0 : 1;
        b.FlatAppearance.BorderColor = Theme.Border;
        return b;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _closing = true;
        base.OnFormClosing(e);
    }

    static bool HasClipboardYouTubeCookies()
    {
        try
        {
            if (!Clipboard.ContainsText()) return false;
            return BrowserSessionService.LooksLikeYouTubeCookies(Clipboard.GetText() ?? "");
        }
        catch { return false; }
    }

    void TryAutoConsumeClipboard()
    {
        if (_channelPickerOnly || _busy || _closing || !string.IsNullOrWhiteSpace(_txtCookies.Text)) return;
        try
        {
            if (!Clipboard.ContainsText()) return;
            string clip = Clipboard.GetText() ?? "";
            if (string.IsNullOrWhiteSpace(clip) || string.Equals(clip, _lastAutoClip, StringComparison.Ordinal)) return;
            if (!BrowserSessionService.LooksLikeYouTubeCookies(clip)) return;
            _lastAutoClip = clip;
            _txtCookies.Text = clip;
            ProcessCookiesContentAsync(clip, "clipboard");
        }
        catch { }
    }

    public static void OpenYouTubeMusicInBrowser()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://music.youtube.com/") { UseShellExecute = true });
        }
        catch { }
    }

    void SubmitBoxOrClipboard()
    {
        if (_busy || _closing || _channelPickerOnly) return;
        string raw = _txtCookies.Text;
        string source = "pasted text";
        if (string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                if (Clipboard.ContainsText())
                    raw = Clipboard.GetText() ?? "";
            }
            catch { raw = ""; }
            source = "clipboard";
            if (!string.IsNullOrWhiteSpace(raw))
                _txtCookies.Text = raw;
        }
        if (string.IsNullOrWhiteSpace(raw))
        {
            SetStatus("Copy request headers / cURL from Chrome F12 (or cookies.txt) first.", true);
            return;
        }
        if (!BrowserSessionService.LooksLikeYouTubeCookies(raw))
        {
            SetStatus("Clipboard or pasted text does not contain YouTube session cookies yet.", true);
            return;
        }
        ProcessCookiesContentAsync(raw, source);
    }

    void HandleFileDrop(DragEventArgs e)
    {
        try
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0 && File.Exists(files[0]))
                TryImportFile(files[0]);
        }
        catch { }
    }

    void BrowseCookiesFile()
    {
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Import YouTube / Google cookies.txt or .json";
            ofd.Filter = "Cookies files (*.txt;*.json)|*.txt;*.json|All files (*.*)|*.*";
            try
            {
                List<string> dl = BrowserSessionService.GetDownloadsSearchDirs();
                if (dl.Count > 0) ofd.InitialDirectory = dl[0];
            }
            catch { }
            if (ofd.ShowDialog(this) == DialogResult.OK)
                TryImportFile(ofd.FileName);
        }
    }

    void TryImportFile(string path)
    {
        if (_busy || _closing || string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        string content;
        try
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader sr = new StreamReader(fs, System.Text.Encoding.UTF8))
                content = sr.ReadToEnd();
        }
        catch
        {
            SetStatus("Could not read file — try again.", true);
            return;
        }

        if (!BrowserSessionService.LooksLikeYouTubeCookies(content))
        {
            SetStatus("No YouTube sign-in cookies found in " + Path.GetFileName(path) + ".", true);
            return;
        }
        _txtCookies.Text = content;
        ProcessCookiesContentAsync(content, Path.GetFileName(path));
    }

    void ProcessCookiesContentAsync(string content, string sourceLabel)
    {
        if (_busy || _closing) return;
        _busy = true;
        _btnConnect.Enabled = false;
        SetStatus("Verifying YouTube Music session (" + sourceLabel + ")...", false);

        ThreadPool.QueueUserWorkItem(delegate
        {
            BrowserSessionService.CookiesImportCandidateResult prep = BrowserSessionService.PrepareCookiesImport(content);
            bool savedDirect = false;
            if (prep.Ok && (prep.Accounts == null || prep.Accounts.Count <= 1))
                savedDirect = BrowserSessionService.FinalizeCookiesImport(prep, null);

            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (_closing) return;
                    _busy = false;
                    _btnConnect.Enabled = true;
                    if (!prep.Ok)
                    {
                        SetStatus(prep.Error, true);
                        return;
                    }
                    if (prep.Accounts != null && prep.Accounts.Count > 1)
                    {
                        ShowAccountPicker(prep);
                        return;
                    }
                    if (savedDirect)
                    {
                        Connected = true;
                        DialogResult = DialogResult.OK;
                        Close();
                    }
                    else
                    {
                        SetStatus("Could not activate that YouTube session.", true);
                    }
                }));
            }
            catch { }
        });
    }

    void ShowAccountPicker(BrowserSessionService.CookiesImportCandidateResult prep)
    {
        _pendingPrep = prep;
        _lblTitle.Text = "Choose YouTube Channel";
        _lblSub.Text = "Select which YouTube Music channel to connect:";
        _inputCard.Visible = false;
        _btnConnect.Visible = false;
        _lnkOpenYtm.Visible = false;
        _lnkBrowse.Visible = false;
        _lnkPopup.Visible = false;
        _btnCancel.Left = 336;

        _channelList.Visible = true;
        _channelList.Controls.Clear();
        _lblStatus.Top = 236;
        _lblStatus.Width = 300;
        SetStatus("", false);

        int y = 0;
        for (int i = 0; i < prep.Accounts.Count; i++)
        {
            BrowserSessionService.YouTubeAccountCandidate acct = prep.Accounts[i];
            string subLine = !string.IsNullOrEmpty(acct.Handle) ? acct.Handle : (!string.IsNullOrEmpty(acct.Email) ? acct.Email : "YouTube channel");
            if (!string.IsNullOrEmpty(acct.Email) && !string.IsNullOrEmpty(acct.Handle) &&
                !string.Equals(acct.Email, acct.Handle, StringComparison.OrdinalIgnoreCase))
                subLine = acct.Handle + " · " + acct.Email;
            if (acct.IsSelected) subLine += " (Active)";

            Button row = new Button
            {
                Location = new Point(0, y),
                Size = new Size(368, 46),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = acct.IsSelected ? Theme.SurfaceTop : Theme.SurfaceHigh,
                ForeColor = Theme.Text,
                Font = new Font("Segoe UI Semibold", 9.2f),
                Text = "  " + (string.IsNullOrEmpty(acct.Name) ? "YouTube Account" : acct.Name) + "\r\n  " + subLine
            };
            row.FlatAppearance.BorderSize = 1;
            row.FlatAppearance.BorderColor = acct.IsSelected ? Theme.Accent : Theme.Border;
            BrowserSessionService.YouTubeAccountCandidate picked = acct;
            row.Click += delegate { FinalizePickedAccount(picked); };
            _channelList.Controls.Add(row);
            y += 52;
        }
    }

    void FinalizePickedAccount(BrowserSessionService.YouTubeAccountCandidate picked)
    {
        if (_busy || _closing || _pendingPrep == null) return;
        _busy = true;
        SetStatus("Connecting " + (string.IsNullOrEmpty(picked.Name) ? "channel" : picked.Name) + "...", false);

        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = BrowserSessionService.FinalizeCookiesImport(_pendingPrep, picked);
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (_closing) return;
                    _busy = false;
                    if (ok)
                    {
                        Connected = true;
                        DialogResult = DialogResult.OK;
                        Close();
                    }
                    else
                    {
                        SetStatus("Could not activate that channel.", true);
                    }
                }));
            }
            catch { }
        });
    }

    void SetStatus(string text, bool isError)
    {
        _lblStatus.ForeColor = isError ? Color.FromArgb(255, 148, 148) : Theme.Accent;
        _lblStatus.Text = text ?? "";
    }

    internal static void FindDownloadsCandidates(List<string> dirs, Dictionary<string, DateTime> baseline, DateTime nowUtc,
        out string newlyWrittenPath, out List<string> recentCookieFiles)
    {
        newlyWrittenPath = null;
        DateTime newestNewUtc = DateTime.MinValue;
        List<KeyValuePair<DateTime, string>> recent = new List<KeyValuePair<DateTime, string>>();

        if (dirs != null)
        {
            string[] globs = new string[] { "*.txt", "*.json" };
            for (int d = 0; d < dirs.Count; d++)
            {
                string dir = dirs[d];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                for (int g = 0; g < globs.Length; g++)
                {
                    string[] files;
                    try { files = Directory.GetFiles(dir, globs[g]); }
                    catch { continue; }
                    for (int i = 0; i < files.Length; i++)
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(files[i]);
                            if (fi.Length <= 0 || fi.Length > 524288) continue;
                            DateTime mUtc = fi.LastWriteTimeUtc;
                            bool isNew = false;
                            if (baseline != null)
                            {
                                DateTime prev;
                                if (!baseline.TryGetValue(fi.FullName, out prev) || mUtc > prev.AddMilliseconds(250))
                                    isNew = true;
                            }
                            if (isNew && mUtc > newestNewUtc)
                            {
                                newestNewUtc = mUtc;
                                newlyWrittenPath = fi.FullName;
                            }
                            string nameLower = fi.Name.ToLowerInvariant();
                            if ((nowUtc - mUtc).TotalMinutes <= 15 &&
                                (nameLower.Contains("cookie") || nameLower.Contains("youtube")))
                                recent.Add(new KeyValuePair<DateTime, string>(mUtc, fi.FullName));
                        }
                        catch { }
                    }
                }
            }
        }

        recent.Sort(delegate(KeyValuePair<DateTime, string> a, KeyValuePair<DateTime, string> b)
        {
            return b.Key.CompareTo(a.Key);
        });
        recentCookieFiles = new List<string>();
        for (int i = 0; i < recent.Count && i < 3; i++)
            recentCookieFiles.Add(recent[i].Value);
    }
}
