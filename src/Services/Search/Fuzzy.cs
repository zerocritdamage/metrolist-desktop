using System;
using System.Text;

// ===============================================================
//  Small fuzzy matcher for the search suggestions: prefix, word prefix, contains, one-typo and in-order letters.
// ===============================================================
static class Fuzzy
{
    public static string Norm(string s)
    {
        StringBuilder sb = new StringBuilder();
        bool space = false;
        foreach (char c in (s ?? "").ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) { sb.Append(c); space = false; }
            else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
        }
        return sb.ToString().Trim();
    }

    // 0 = no match, higher = better
    public static double Score(string query, string candidate)
    {
        string q = Norm(query), c = Norm(candidate);
        if (q.Length == 0 || c.Length == 0) return 0;
        if (c == q) return 120;
        if (c.StartsWith(q)) return 100 - Math.Min(20, c.Length - q.Length) * 0.5;
        string[] words = c.Split(' ');
        foreach (string w in words) if (w.StartsWith(q)) return 85;
        if (c.Contains(q)) return 65;
        if (q.Length >= 3)
        {
            int best = Lev(q, c.Length > q.Length ? c.Substring(0, q.Length) : c);
            foreach (string w in words) best = Math.Min(best, Lev(q, w.Length > q.Length ? w.Substring(0, q.Length) : w));
            if (best <= 1) return 55;
            if (best <= 2 && q.Length >= 6) return 40;
            int i = 0;
            foreach (char ch in c) if (i < q.Length && ch == q[i]) i++;
            if (i == q.Length) return 30;
        }
        return 0;
    }

    static int Lev(string a, string b)
    {
        int[] prev = new int[b.Length + 1], cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            int[] t = prev; prev = cur; cur = t;
        }
        return prev[b.Length];
    }
}
