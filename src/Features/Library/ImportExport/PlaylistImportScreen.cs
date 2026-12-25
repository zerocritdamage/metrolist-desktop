using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

static class PlaylistImportDialog
{
    public static string SimplifySearchQuery(string title, string artist)
    {
        string t = (title ?? "").Trim();
        if (!string.IsNullOrEmpty(t))
        {
            string cleaned = Regex.Replace(t, @"\s*[\(\[]\s*(?:feat\.?|ft\.?|featuring|with|remaster(?:ed)?|explicit|single\s+version|album\s+version|radio\s+edit|bonus\s+track|live|acoustic|mono|stereo|deluxe)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\s+-\s+(?:remaster(?:ed)?|single\s+version|album\s+version|radio\s+edit|bonus\s+track|live|acoustic|mono|stereo|\d{4}\s+remaster).*$", "", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\s{2,}", " ").Trim();
            if (!string.IsNullOrEmpty(cleaned)) t = cleaned;
        }

        string a = (artist ?? "").Trim();
        if (!string.IsNullOrEmpty(a))
        {
            Match mSep = Regex.Match(a, @"(?:\s*(?:,|;|&)\s*|\s+(?:feat\.?|ft\.?|featuring)\s+)", RegexOptions.IgnoreCase);
            if (mSep.Success && mSep.Index > 0)
                a = a.Substring(0, mSep.Index).Trim();
        }

        return (t + " " + a).Trim();
    }

    public static Track ResolveImportedRow(ImportedTrackRow row, Func<string, string, string, int, Track> resolveOnline)
    {
        if (row == null) return null;
        string url = (row.Url ?? "").Trim();
        if (!string.IsNullOrEmpty(url))
        {
            Match m = Regex.Match(url, @"(?:v=|youtu\.be/|shorts/)([A-Za-z0-9_-]{11})");
            if (m.Success)
            {
                string vid = m.Groups[1].Value;
                if (resolveOnline != null)
                    return resolveOnline(vid, string.IsNullOrEmpty(row.Title) ? vid : row.Title, row.Artist ?? "", row.Dur);
            }
            if (File.Exists(url))
                return Track.FromPath(url);
        }

        string query = ((row.Title ?? "") + " " + (row.Artist ?? "")).Trim();
        if (string.IsNullOrEmpty(query)) return null;
        try
        {
            List<YouTubeSongItem> hits = YouTubeService.SearchSongs(query);
            string simpleQuery = null;
            if (hits == null || hits.Count == 0 || hits[0] == null || string.IsNullOrEmpty(hits[0].VideoId))
            {
                simpleQuery = SimplifySearchQuery(row.Title, row.Artist);
                if (!string.IsNullOrEmpty(simpleQuery) && !string.Equals(simpleQuery, query, StringComparison.OrdinalIgnoreCase))
                    hits = YouTubeService.SearchSongs(simpleQuery);
            }
            if (hits == null || hits.Count == 0 || hits[0] == null || string.IsNullOrEmpty(hits[0].VideoId))
            {
                string videoQuery = !string.IsNullOrEmpty(simpleQuery) ? simpleQuery : query;
                hits = YouTubeService.SearchVideos(videoQuery);
            }
            if (hits != null && hits.Count > 0 && hits[0] != null && !string.IsNullOrEmpty(hits[0].VideoId))
            {
                YouTubeSongItem h = hits[0];
                if (resolveOnline != null)
                    return resolveOnline(h.VideoId, h.Title ?? row.Title, h.Artist ?? row.Artist, h.DurationSeconds > 0 ? h.DurationSeconds : row.Dur);
            }
        }
        catch { }
        return null;
    }
}

class PlaylistImportNoticeDialog : M3DialogForm
{
    readonly M3TextField tb;

    PlaylistImportNoticeDialog(string playlistName, int addedCount, int sourceTotal, List<ImportedSkippedTrack> skipped)
        : base("Playlist Import Details", Dimensions.Dp(460), Dimensions.Dp(420))
    {
        int dlgW = ClientSize.Width;
        int dlgH = ClientSize.Height;
        int pad = Dimensions.Dp(16);

        Label lblHdr = AddSectionLabel(
            string.Format("Added {0} of {1} songs to \"{2}\"", addedCount, sourceTotal, string.IsNullOrEmpty(playlistName) ? "Playlist" : playlistName),
            pad, pad, dlgW - pad * 2, Dimensions.Dp(20), true);

        int botH = Dimensions.Dp(34);
        int botY = dlgH - botH - Dimensions.Dp(14);

        tb = AddTextField(pad, lblHdr.Bottom + Dimensions.Dp(8), dlgW - pad * 2, botY - lblHdr.Bottom - Dimensions.Dp(16));
        tb.Multiline = true;
        tb.ReadOnly = true;
        tb.ScrollBars = ScrollBars.Vertical;
        tb.Font = Theme.Small;
        tb.Text = FormatSummaryText(playlistName, addedCount, sourceTotal, skipped);
        tb.SelectionStart = 0;
        tb.SelectionLength = 0;

        int gap = Dimensions.Dp(10);
        int btnW = (dlgW - pad * 2 - gap) / 2;

        FlatBtn btnCopy = AddActionButton("Copy list", M3ButtonStyle.Tonal, pad, botY, btnW, botH);
        btnCopy.Click += delegate { try { Clipboard.SetText(tb.Text ?? ""); } catch { } };

        FlatBtn btnClose = AddActionButton("Close", M3ButtonStyle.Filled, pad + btnW + gap, botY, dlgW - pad - (pad + btnW + gap), botH);
        btnClose.Click += delegate { Close(); };
    }

    public static string FormatSummaryText(string playlistName, int addedCount, int sourceTotal, List<ImportedSkippedTrack> skipped)
    {
        StringBuilder sb = new StringBuilder();
        string pl = string.IsNullOrEmpty(playlistName) ? "Playlist" : playlistName;
        sb.AppendLine("Playlist: " + pl);
        sb.AppendLine(string.Format("Added: {0} / {1} songs", addedCount, sourceTotal));
        int skipCount = skipped != null ? skipped.Count : 0;
        if (skipCount > 0)
        {
            sb.AppendLine();
            sb.AppendLine(string.Format("Skipped ({0}):", skipCount));
            for (int i = 0; i < skipCount; i++)
            {
                ImportedSkippedTrack item = skipped[i];
                if (item == null) continue;
                string label = string.IsNullOrEmpty(item.Label) ? "Unknown track" : item.Label;
                string reason = string.IsNullOrEmpty(item.Reason) ? "Skipped" : item.Reason;
                sb.AppendLine(string.Format("{0}. {1} ({2})", i + 1, label, reason));
            }
        }
        return sb.ToString();
    }

    public static void Show(IWin32Window owner, string playlistName, int addedCount, int sourceTotal, List<ImportedSkippedTrack> skipped)
    {
        using (PlaylistImportNoticeDialog dlg = new PlaylistImportNoticeDialog(playlistName, addedCount, sourceTotal, skipped))
            dlg.ShowDialog(owner);
    }
}
