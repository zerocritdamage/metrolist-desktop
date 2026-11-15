using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{    // ===============================================================
    //  1:1 Metrolist OnlineSearchSuggestionViewModel Logic
    //  (OnlineSearchScreen.kt + YouTube.searchSuggestions(WEB_REMIX))
    // ===============================================================
    void UpdateSuggestions()
    {
        if (suggest != null) suggest.SetItems(null);
        string q = search.Query.Trim();
        suggestGen++;
        if (view != ViewKind.Search) return;
        if (q.Length == 0)
        {
            searchSuggestQueries.Clear();
            searchSuggestItems.Clear();
            suggestTimer.Stop();
            RefreshList(false);
            return;
        }
        suggestTimer.Stop();
        suggestTimer.Start();
        RefreshList(false);
    }

    void FetchRemoteSuggestions()
    {
        string q = search.Query.Trim();
        if (q.Length == 0 || view != ViewKind.Search) return;
        int gen = suggestGen;
        MetrolistBrowse.FetchSearchSuggestions(q, delegate(List<string> queries, List<SearchYTItem> recItems)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != suggestGen || view != ViewKind.Search || search.Query.Trim() != q) return;
                    searchSuggestQueries = queries ?? new List<string>();
                    searchSuggestItems = recItems ?? new List<SearchYTItem>();
                    RefreshList(true);
                }));
            }
            catch { }
        });
    }

    void PickSuggestion(Suggestion sg)
    {
        if (suggest != null) suggest.SetItems(null);
        if (sg == null) return;
        if (sg.Kind == 1 && sg.T != null)
        {
            search.SetQueryQuiet("");
            StartQueue(new List<Track> { sg.T }, 0, false);
            return;
        }
        search.SetQueryQuiet(sg.Text);
        DoOnlineSearch(sg.Text);
    }
}
