using System;
using System.Collections.Generic;

// 1:1 port of ui/screens/HistoryContent.kt
partial class AppWindow
{
    void BuildHistoryRows(List<Row> rows, Func<Track, bool> match, out string countText)
    {
        Row hChipRow = new Row();
        hChipRow.IsChipRow = true;
        bool hasHist = historyEntries.Count > 0 || history.Count > 0;
        hChipRow.Chips = hasHist ? new string[] { "Local", "Clear history" } : new string[] { "Local" };
        hChipRow.SelectedChip = 0;
        hChipRow.ChipClicked = delegate(int cIdx)
        {
            if (cIdx == 1)
            {
                ClearHistoryData();
                RefreshList(false);
            }
        };
        rows.Add(hChipRow);

        int shownCount = 0;
        DateTime nowLocal = DateTime.Now;
        List<HistoryEntry> srcEntries = historyEntries;
        if (srcEntries.Count == 0 && history.Count > 0)
        {
            srcEntries = new List<HistoryEntry>();
            foreach (string hk in history) srcEntries.Add(new HistoryEntry { Ts = 0, Src = hk });
        }

        string curBucket = null;
        foreach (HistoryEntry he in srcEntries)
        {
            Track ht = ResolveTrackByKey(he.Src);
            if (ht == null || !match(ht)) continue;
            string b = HistoryBucketForTs(he.Ts, nowLocal);
            if (!string.Equals(b, curBucket, StringComparison.Ordinal))
            {
                curBucket = b;
                rows.Add(new Row { Head = curBucket });
            }
            rows.Add(new Row { T = ht, RowSubTail = FormatRelativeHistoryTime(he.Ts, nowLocal) });
            shownCount++;
        }
        countText = shownCount + (shownCount == 1 ? " song" : " songs");
        list.EmptyText = "No listening history yet.\nSongs you play will appear here.";
    }

    static string FormatRelativeHistoryTime(long ts, DateTime nowLocal)
    {
        if (ts <= 0) return "";
        DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime dt = epoch.AddSeconds(ts).ToLocalTime();
        TimeSpan diff = nowLocal - dt;
        if (diff.TotalMinutes < 1.0) return "Just now";
        if (diff.TotalHours < 1.0) return ((int)Math.Max(1, diff.TotalMinutes)) + "m ago";
        if (diff.TotalHours < 24.0) return ((int)Math.Max(1, diff.TotalHours)) + "h ago";
        if (diff.TotalDays < 2.0) return "Yesterday";
        if (diff.TotalDays < 7.0) return ((int)diff.TotalDays) + "d ago";
        return dt.ToString("MMM d");
    }
}
