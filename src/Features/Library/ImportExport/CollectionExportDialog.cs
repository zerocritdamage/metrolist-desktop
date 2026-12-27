using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// 1:1 port of ui/menu/CollectionExportDialog.kt & CollectionExportFormat.kt
class CollectionExportDialog : M3DialogForm
{
    static string CsvCell(string val)
    {
        string s = val ?? "";
        if (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0 || s.IndexOf('\n') >= 0 || s.IndexOf('\r') >= 0)
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }

    public static string RenderCsv(List<Track> tracks)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Title,Artist,Album,URL");
        if (tracks != null)
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                Track t = tracks[i];
                if (t == null) continue;
                sb.AppendLine(string.Join(",", new string[]
                {
                    CsvCell(t.Title),
                    CsvCell(t.ArtistShown),
                    CsvCell(t.AlbumShown),
                    CsvCell(Track.GetShareUrl(t))
                }));
            }
        }
        return sb.ToString();
    }

    public static string RenderM3u(List<Track> tracks)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("#EXTM3U");
        if (tracks != null)
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                Track t = tracks[i];
                if (t == null) continue;
                int dur = t.Dur > 0 ? t.Dur : -1;
                sb.AppendLine(string.Format("#EXTINF:{0},{1} - {2}", dur, t.ArtistShown, t.Title ?? ""));
                sb.AppendLine(Track.GetShareUrl(t));
            }
        }
        return sb.ToString();
    }

    static string SafeFileName(string title)
    {
        string s = Regex.Replace(title ?? "", @"[^A-Za-z0-9._ -]", "_").Trim();
        return s.Length > 0 ? s : "playlist";
    }

    CollectionExportDialog(string title, List<Track> tracks)
        : base("Export \"" + (title ?? "Playlist") + "\"", Dimensions.Dp(348), Dimensions.Dp(204))
    {
        int dlgW = ClientSize.Width;
        int pad = Dimensions.Dp(18);
        int topY = Dimensions.Dp(6);

        int cnt = tracks != null ? tracks.Count : 0;
        Label lbl = new Label();
        lbl.Text = "Export " + cnt + (cnt == 1 ? " track" : " tracks") + " as a portable playlist file.";
        lbl.ForeColor = Theme.Muted;
        lbl.AutoSize = false;
        lbl.SetBounds(pad, topY, dlgW - pad * 2, Dimensions.Dp(24));
        Controls.Add(lbl);

        int btnW = dlgW - pad * 2;
        int btnH = Dimensions.Dp(40);
        int gap = Dimensions.Dp(10);

        FlatBtn btnCsv = AddActionButton("Export as CSV (.csv)", M3ButtonStyle.Tonal, pad, lbl.Bottom + Dimensions.Dp(10), btnW, btnH);
        btnCsv.Click += delegate { SaveExport(title, "csv", "CSV File (*.csv)|*.csv", RenderCsv(tracks)); };

        FlatBtn btnM3u = AddActionButton("Export as M3U (.m3u)", M3ButtonStyle.Tonal, pad, btnCsv.Bottom + gap, btnW, btnH);
        btnM3u.Click += delegate { SaveExport(title, "m3u", "M3U Playlist (*.m3u)|*.m3u", RenderM3u(tracks)); };

        int cancelH = Dimensions.Dp(36);
        int cancelW = Math.Max(Dimensions.Dp(74), (int)Math.Ceiling(Txt.Measure("Cancel", Theme.BodyBold)) + Dimensions.Dp(24));
        int cancelY = btnM3u.Bottom + Dimensions.Dp(14);
        FlatBtn btnCancel = AddActionButton("Cancel", M3ButtonStyle.Text, dlgW - pad - cancelW, cancelY, cancelW, cancelH);
        btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
        if (ClientSize.Height != btnCancel.Bottom + Dimensions.Dp(14))
            ClientSize = new Size(dlgW, btnCancel.Bottom + Dimensions.Dp(14));
    }

    void SaveExport(string title, string ext, string filter, string content)
    {
        using (SaveFileDialog sfd = new SaveFileDialog())
        {
            sfd.Title = "Export Playlist";
            sfd.Filter = filter;
            sfd.FileName = SafeFileName(title) + "." + ext;
            if (sfd.ShowDialog(ModalOwner) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(sfd.FileName, content, Encoding.UTF8);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                M3DialogForm.ShowAlert(ModalOwner, "Export Error", "Export failed: " + ex.Message);
            }
        }
    }

    public static DialogResult Show(IWin32Window owner, string collectionTitle, List<Track> tracks)
    {
        using (CollectionExportDialog dlg = new CollectionExportDialog(collectionTitle, tracks))
            return dlg.ShowDialog(owner);
    }
}
