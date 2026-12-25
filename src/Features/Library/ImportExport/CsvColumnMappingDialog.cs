using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class CsvColumnMapping
{
    public bool HasHeader = true;
    public int TitleCol = -1;
    public int ArtistCol = -1;
    public int AlbumCol = -1;
    public int UrlCol = -1;
}

class ImportedTrackRow
{
    public string Title = "";
    public string Artist = "";
    public string Album = "";
    public string Url = "";
    public int Dur;
}

// 1:1 port of ui/menu/CsvColumnMappingDialog.kt & playlistimport/CsvPlaylist.kt
static class PlaylistFileParser
{
    public static List<string[]> ParseCsvFile(string path)
    {
        return ParseDelimitedFile(path, ',');
    }

    public static List<string[]> ParseTsvFile(string path)
    {
        return ParseDelimitedFile(path, '\t');
    }

    public static List<string[]> ParseDelimitedFile(string path, char delim)
    {
        return ParseDelimitedText(File.ReadAllText(path, Encoding.UTF8), delim);
    }

    public static List<string[]> ParseDelimitedText(string raw, char delim)
    {
        List<string[]> rows = new List<string[]>();
        if (string.IsNullOrEmpty(raw)) return rows;
        List<string> curRow = new List<string>();
        StringBuilder cell = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < raw.Length && raw[i + 1] == '"') { cell.Append('"'); i++; }
                    else inQuotes = false;
                }
                else cell.Append(c);
            }
            else
            {
                if (c == '"') inQuotes = true;
                else if (c == delim) { curRow.Add(cell.ToString().Trim()); cell.Length = 0; }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < raw.Length && raw[i + 1] == '\n') i++;
                    curRow.Add(cell.ToString().Trim());
                    cell.Length = 0;
                    if (HasAnyContent(curRow)) rows.Add(curRow.ToArray());
                    curRow.Clear();
                }
                else cell.Append(c);
            }
        }
        curRow.Add(cell.ToString().Trim());
        if (HasAnyContent(curRow)) rows.Add(curRow.ToArray());
        return rows;
    }

    static bool HasAnyContent(List<string> row)
    {
        for (int i = 0; i < row.Count; i++)
            if (!string.IsNullOrEmpty(row[i])) return true;
        return false;
    }

    public static CsvColumnMapping GuessMapping(List<string[]> rows)
    {
        CsvColumnMapping m = new CsvColumnMapping();
        if (rows == null || rows.Count == 0) return m;
        string[] first = rows[0];
        int hits = 0;
        for (int c = 0; c < first.Length; c++)
        {
            string h = (first[c] ?? "").Trim().ToLowerInvariant();
            if (m.TitleCol < 0 && (h == "title" || h == "track" || h == "song" || h == "track name" || h == "song title" || h == "name"))
            { m.TitleCol = c; hits++; }
            else if (m.ArtistCol < 0 && (h.Contains("artist") || h == "author" || h == "singer"))
            { m.ArtistCol = c; hits++; }
            else if (m.AlbumCol < 0 && h.Contains("album"))
            { m.AlbumCol = c; hits++; }
            else if (m.UrlCol < 0 && (h == "url" || h == "link" || h == "uri" || h.Contains("youtube") || h.Contains("video")))
            { m.UrlCol = c; hits++; }
        }
        m.HasHeader = hits > 0;
        if (m.TitleCol < 0 && first.Length > 0) m.TitleCol = 0;
        if (m.ArtistCol < 0 && first.Length > 1 && m.TitleCol != 1) m.ArtistCol = 1;
        return m;
    }

    public static List<ImportedTrackRow> ExtractCsvTracks(List<string[]> rows, CsvColumnMapping map)
    {
        List<ImportedTrackRow> res = new List<ImportedTrackRow>();
        if (rows == null || map == null) return res;
        int start = map.HasHeader ? 1 : 0;
        for (int i = start; i < rows.Count; i++)
        {
            string[] r = rows[i];
            ImportedTrackRow item = new ImportedTrackRow();
            if (map.TitleCol >= 0 && map.TitleCol < r.Length) item.Title = r[map.TitleCol] ?? "";
            if (map.ArtistCol >= 0 && map.ArtistCol < r.Length) item.Artist = r[map.ArtistCol] ?? "";
            if (map.AlbumCol >= 0 && map.AlbumCol < r.Length) item.Album = r[map.AlbumCol] ?? "";
            if (map.UrlCol >= 0 && map.UrlCol < r.Length) item.Url = r[map.UrlCol] ?? "";
            if (!string.IsNullOrWhiteSpace(item.Title) || !string.IsNullOrWhiteSpace(item.Url))
                res.Add(item);
        }
        return res;
    }

    public static List<ImportedTrackRow> ParseM3uFile(string path)
    {
        return ParseM3uText(File.ReadAllText(path, Encoding.UTF8));
    }

    public static List<ImportedTrackRow> ParseM3uText(string rawText)
    {
        List<ImportedTrackRow> res = new List<ImportedTrackRow>();
        if (string.IsNullOrEmpty(rawText)) return res;
        string pendingTitle = "";
        string pendingArtist = "";
        int pendingDur = 0;
        foreach (string rawLine in rawText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
            {
                string body = line.Substring(8);
                int comma = body.IndexOf(',');
                if (comma >= 0)
                {
                    int.TryParse(body.Substring(0, comma).Trim(), out pendingDur);
                    string disp = body.Substring(comma + 1).Trim();
                    int dash = disp.IndexOf(" - ", StringComparison.Ordinal);
                    if (dash > 0)
                    {
                        pendingArtist = disp.Substring(0, dash).Trim();
                        pendingTitle = disp.Substring(dash + 3).Trim();
                    }
                    else
                    {
                        pendingTitle = disp;
                        pendingArtist = "";
                    }
                }
                continue;
            }
            if (line[0] == '#') continue;

            ImportedTrackRow row = new ImportedTrackRow();
            row.Url = line;
            row.Title = !string.IsNullOrEmpty(pendingTitle) ? pendingTitle : Path.GetFileNameWithoutExtension(line);
            row.Artist = pendingArtist;
            row.Dur = Math.Max(0, pendingDur);
            res.Add(row);
            pendingTitle = "";
            pendingArtist = "";
            pendingDur = 0;
        }
        return res;
    }

    public static List<ImportedTrackRow> ParseJsonFile(string path)
    {
        return ParseJsonText(File.ReadAllText(path, Encoding.UTF8));
    }

    public static List<ImportedTrackRow> ParseJsonText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new List<ImportedTrackRow>();
        try
        {
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            object parsed = js.DeserializeObject(raw);
            if (parsed is IList) return ParseJsonTrackArray(parsed as IList);
            Dictionary<string, object> dict = parsed as Dictionary<string, object>;
            if (dict != null)
            {
                object arr;
                if (dict.TryGetValue("tracks", out arr) && arr is IList) return ParseJsonTrackArray(arr as IList);
                if (dict.TryGetValue("songs", out arr) && arr is IList) return ParseJsonTrackArray(arr as IList);
                if (dict.TryGetValue("items", out arr) && arr is IList) return ParseJsonTrackArray(arr as IList);
            }
        }
        catch { }
        return new List<ImportedTrackRow>();
    }

    public static List<ImportedTrackRow> ParseJsonTrackArray(IList list)
    {
        List<ImportedTrackRow> res = new List<ImportedTrackRow>();
        if (list == null) return res;
        for (int i = 0; i < list.Count; i++)
        {
            Dictionary<string, object> d = list[i] as Dictionary<string, object>;
            if (d == null) continue;
            ImportedTrackRow r = new ImportedTrackRow();
            r.Title = ReadAnyJsonStr(d, "title", "name", "track", "song");
            r.Artist = ReadAnyJsonStr(d, "artist", "artistName", "author", "uploader", "subtitle");
            if (string.IsNullOrEmpty(r.Artist))
            {
                object ao;
                if (d.TryGetValue("artists", out ao) && ao is IList && (ao as IList).Count > 0)
                {
                    object first = (ao as IList)[0];
                    Dictionary<string, object> ad = first as Dictionary<string, object>;
                    r.Artist = ad != null ? ReadAnyJsonStr(ad, "name", "artist") : (first != null ? first.ToString() : "");
                }
            }
            r.Album = ReadAnyJsonStr(d, "album", "albumName");
            r.Url = ReadAnyJsonStr(d, "url", "link", "uri");
            if (string.IsNullOrEmpty(r.Url))
            {
                string vid = ReadAnyJsonStr(d, "videoId", "id");
                if (vid.Length == 11) r.Url = "https://music.youtube.com/watch?v=" + vid;
            }
            string durStr = ReadAnyJsonStr(d, "duration", "dur");
            int sec;
            if (int.TryParse(durStr, out sec) && sec > 0) r.Dur = sec;
            if (!string.IsNullOrWhiteSpace(r.Title) || !string.IsNullOrWhiteSpace(r.Url))
                res.Add(r);
        }
        return res;
    }

    static string ReadAnyJsonStr(Dictionary<string, object> d, params string[] keys)
    {
        for (int i = 0; i < keys.Length; i++)
        {
            object v;
            if (d.TryGetValue(keys[i], out v) && v != null && !(v is IList) && !(v is Dictionary<string, object>))
            {
                string s = v.ToString().Trim();
                if (!string.IsNullOrEmpty(s)) return s;
            }
        }
        return "";
    }

    public static List<ImportedTrackRow> ParsePlainText(string raw)
    {
        List<ImportedTrackRow> res = new List<ImportedTrackRow>();
        if (string.IsNullOrWhiteSpace(raw)) return res;
        foreach (string rawLine in raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
            ImportedTrackRow r = new ImportedTrackRow();
            if (Regex.IsMatch(line, @"(?:v=|youtu\.be/|shorts/)([A-Za-z0-9_-]{11})"))
            {
                r.Url = line;
            }
            else
            {
                int dash = line.IndexOf(" - ", StringComparison.Ordinal);
                if (dash > 0)
                {
                    r.Artist = line.Substring(0, dash).Trim();
                    r.Title = line.Substring(dash + 3).Trim();
                }
                else
                {
                    r.Title = line;
                }
            }
            res.Add(r);
        }
        return res;
    }
}

class CsvColumnMappingDialog : M3DialogForm
{
    readonly List<string[]> rows;
    readonly int colCount;
    readonly M3CheckRow chkHeader;
    readonly M3DropdownButton[] colButtons = new M3DropdownButton[4];
    readonly int[] selectedCols = new int[4];
    readonly M3TextField previewBox;
    bool accepted;

    CsvColumnMappingDialog(List<string[]> csvRows, CsvColumnMapping initial)
        : base("Map CSV Columns", Dimensions.Dp(480), Dimensions.Dp(548))
    {
        rows = csvRows ?? new List<string[]>();
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].Length > colCount) colCount = rows[i].Length;

        int dlgW = ClientSize.Width;
        int dlgH = ClientSize.Height;
        int pad = Dimensions.Dp(16);

        Label lPrev = AddSectionLabel("Preview (first rows)", pad, pad, dlgW - pad * 2, Dimensions.Dp(18), true);

        previewBox = AddTextField(pad, lPrev.Bottom + Dimensions.Dp(4), dlgW - pad * 2, Dimensions.Dp(130));
        previewBox.Multiline = true;
        previewBox.ReadOnly = true;
        previewBox.ScrollBars = ScrollBars.Both;
        previewBox.InnerTextBox.WordWrap = false;
        previewBox.Font = Theme.PxFont("Consolas", 8.5f);

        chkHeader = AddCheckRow("First row is column header", null, initial.HasHeader,
            pad, previewBox.Bottom + Dimensions.Dp(10), dlgW - pad * 2, Dimensions.Dp(40));

        selectedCols[0] = initial.TitleCol;
        selectedCols[1] = initial.ArtistCol;
        selectedCols[2] = initial.AlbumCol;
        selectedCols[3] = initial.UrlCol;

        string[] rowLabels = new string[] { "Song title", "Artist", "Album", "URL / link" };
        int y = chkHeader.Bottom + Dimensions.Dp(12);
        for (int s = 0; s < 4; s++)
            colButtons[s] = AddSelectorRow(rowLabels[s], s, pad, ref y, dlgW);

        RefreshSelectorLabels();
        UpdatePreviewText();

        chkHeader.CheckedChanged += delegate
        {
            RefreshSelectorLabels();
            UpdatePreviewText();
        };

        int btnW = Dimensions.Dp(96);
        int btnH = Dimensions.Dp(34);
        int botY = dlgH - btnH - Dimensions.Dp(14);

        FlatBtn btnCancel = AddActionButton("Cancel", M3ButtonStyle.Outlined, dlgW - pad - btnW * 2 - Dimensions.Dp(10), botY, btnW, btnH);
        btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

        FlatBtn btnOk = AddActionButton("Continue", M3ButtonStyle.Filled, dlgW - pad - btnW, botY, btnW, btnH);
        btnOk.Click += delegate
        {
            if (selectedCols[0] < 0 && selectedCols[3] < 0)
            {
                M3DialogForm.ShowAlert(this, "CSV Mapping", "Select at least a Song title or URL column.");
                return;
            }
            accepted = true;
            DialogResult = DialogResult.OK;
            Close();
        };
    }

    M3DropdownButton AddSelectorRow(string label, int slot, int pad, ref int y, int dlgW)
    {
        int lblW = Dimensions.Dp(110);
        Label l = new Label();
        l.Text = label;
        l.ForeColor = Theme.Muted;
        l.TextAlign = ContentAlignment.MiddleLeft;
        l.SetBounds(pad, y, lblW, Dimensions.Dp(36));
        Controls.Add(l);

        M3DropdownButton btn = AddDropdownButton("(None)", pad + lblW, y, dlgW - pad * 2 - lblW, Dimensions.Dp(36));
        btn.Click += delegate
        {
            string[] options = BuildColumnOptions();
            int curChoice = (selectedCols[slot] >= 0 && selectedCols[slot] < colCount) ? (selectedCols[slot] + 1) : 0;
            int picked = Dialogs.Choose(this, label, options, curChoice);
            if (picked >= 0)
            {
                selectedCols[slot] = picked - 1;
                RefreshSelectorLabels();
            }
        };
        y += Dimensions.Dp(42);
        return btn;
    }

    string[] BuildColumnOptions()
    {
        string[] opts = new string[colCount + 1];
        opts[0] = "(None)";
        string[] first = rows.Count > 0 ? rows[0] : new string[0];
        for (int c = 0; c < colCount; c++)
        {
            opts[c + 1] = (chkHeader.Checked && c < first.Length && !string.IsNullOrEmpty(first[c]))
                ? string.Format("Col {0}: {1}", c + 1, first[c])
                : string.Format("Column {0}", c + 1);
        }
        return opts;
    }

    void RefreshSelectorLabels()
    {
        string[] opts = BuildColumnOptions();
        for (int s = 0; s < 4; s++)
        {
            int idx = (selectedCols[s] >= 0 && selectedCols[s] < colCount) ? (selectedCols[s] + 1) : 0;
            colButtons[s].Text = opts[Math.Max(0, Math.Min(opts.Length - 1, idx))];
        }
    }

    void UpdatePreviewText()
    {
        StringBuilder sb = new StringBuilder();
        int lim = Math.Min(5, rows.Count);
        for (int r = 0; r < lim; r++)
        {
            string prefix = (r == 0 && chkHeader.Checked) ? "[HDR] " : string.Format("[{0}]   ", r + (chkHeader.Checked ? 0 : 1));
            sb.Append(prefix).AppendLine(string.Join("  |  ", rows[r]));
        }
        previewBox.Text = sb.ToString();
    }

    public static bool Show(IWin32Window owner, List<string[]> rows, out CsvColumnMapping mapping)
    {
        CsvColumnMapping initial = PlaylistFileParser.GuessMapping(rows);
        using (CsvColumnMappingDialog dlg = new CsvColumnMappingDialog(rows, initial))
        {
            if (dlg.ShowDialog(owner) == DialogResult.OK && dlg.accepted)
            {
                mapping = new CsvColumnMapping
                {
                    HasHeader = dlg.chkHeader.Checked,
                    TitleCol = dlg.selectedCols[0],
                    ArtistCol = dlg.selectedCols[1],
                    AlbumCol = dlg.selectedCols[2],
                    UrlCol = dlg.selectedCols[3]
                };
                return true;
            }
        }
        mapping = null;
        return false;
    }
}
