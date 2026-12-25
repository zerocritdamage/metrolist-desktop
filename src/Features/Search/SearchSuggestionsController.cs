using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{    // ===============================================================
    //  1:1 Metrolist OnlineSearchSuggestionViewModel Logic
    //  (OnlineSearchScreen.kt + YouTube.searchSuggestions(WEB_REMIX))
    // ===============================================================
    void UpdateSuggestions()
    {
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
}
