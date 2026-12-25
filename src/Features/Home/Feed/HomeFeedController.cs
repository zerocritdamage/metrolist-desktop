using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{    // ---------------- recommendations (local taste profile) ----------------
    static List<string> WeightedPick(List<string> pool, int n, Random rnd)
    {
        List<string> left = new List<string>(pool), res = new List<string>();
        while (res.Count < n && left.Count > 0)
        {
            double total = 0;
            foreach (string a in left) total += Taste.Score(a) + 0.4;
            double r = rnd.NextDouble() * total;
            int idx = 0;
            for (; idx < left.Count - 1; idx++)
            {
                r -= Taste.Score(left[idx]) + 0.4;
                if (r <= 0) break;
            }
            res.Add(left[idx]);
            left.RemoveAt(idx);
        }
        return res;
    }

    string ActiveHomeChipParams()
    {
        if (homeMoodChip < 0 || homeMoodChip >= MetrolistBrowse.MoodChips.Length || liveHomeChips == null) return null;
        string mood = MetrolistBrowse.MoodChips[homeMoodChip];
        foreach (HomeChip hc in liveHomeChips)
            if (string.Equals(hc.Title, mood, StringComparison.OrdinalIgnoreCase)) return hc.Params;
        return null;
    }

    void OnBrowserSessionChanged()
    {
        UpdateAccountAvatarButton();
        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
        if (simplifiedMode)
        {
            TryCompleteStartupSplash(true);
            if (view == ViewKind.Settings) RefreshSettings();
            return;
        }
        if (BrowserSessionService.IsAuthenticated)
        {
            if (startupSplash != null && startupSplash.IsActive)
                startupSplash.SetStatus("Loading Home feed...");
            recGen++;
            recLoading = false;
            InvalidateHomeRowsCache();
            RefreshHomeFeed(true);
            SyncAccountLibrary(true, false);
        }
        else
        {
            ClearAccountLibrarySyncState();
            if (view == ViewKind.Home)
            {
                InvalidateHomeRowsCache();
                if (!liveHomeLoaded && !liveHomeLoading) LoadLiveHomePage(ActiveHomeChipParams());
                RefreshRecs(Taste.Dirty);
                RefreshList(true);
            }
        }
        if (view == ViewKind.Settings) RefreshSettings();
    }

    void UpdateAccountAvatarButton()
    {
        if (btnTopAccount == null) return;
        string url = BrowserSessionService.IsAuthenticated ? BrowserSessionService.AccountPhotoUrl : "";
        string key = !string.IsNullOrEmpty(url) ? ("url:" + url) : null;
        if (btnTopAccount.AvatarKey != key)
        {
            btnTopAccount.AvatarKey = key;
            btnTopAccount.Invalidate();
        }
    }

    void OpenAccountDialog()
    {
        AccountDialogOverlay dlg = EnsureAccountDialog();
        HidePlayer();
        if (btnTopAccount != null) { btnTopAccount.Active = true; btnTopAccount.Invalidate(); }
        dlg.ShowOverlay(this);
    }

    void RefreshHomeFeed(bool force)
    {
        CancelPendingHomeBgRefresh();
        CommitPendingTrackRelated();
        InvalidateHomeRowsCache();
        lastHomeBgRefreshAt = DateTime.Now;
        if (force)
        {
            liveHomeLoaded = false;
            liveHomeLoading = false;
            recLoading = false;
        }
        LoadLiveHomePage(ActiveHomeChipParams());
        RefreshRecs(true);
    }

    internal static bool TrackMatchesArtist(Track t, string artistName)
    {
        if (t == null || string.IsNullOrEmpty(artistName)) return false;
        if (string.Equals(t.Artist, artistName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t.ArtistShown, artistName, StringComparison.OrdinalIgnoreCase))
            return true;
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, t.ChannelId);
        foreach (KeyValuePair<string, string> p in parts)
        {
            if (string.Equals(p.Key, artistName, StringComparison.OrdinalIgnoreCase) ||
                YouTubeCatalogService.SameArtist(p.Key, artistName))
                return true;
        }
        return false;
    }

    internal static Track FindArtistTrack(IEnumerable<Track> tracks, string artistName, out int matchCount)
    {
        Track first = null;
        matchCount = 0;
        if (tracks == null || string.IsNullOrEmpty(artistName)) return null;
        foreach (Track t in tracks)
        {
            if (TrackMatchesArtist(t, artistName))
            {
                if (first == null) first = t;
                matchCount++;
            }
        }
        return first;
    }

    internal List<string> CollectHomeArtistNames(IEnumerable<Track> speedCandidates, int maxCount)
    {
        List<string> result = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<string> addToken = delegate(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            foreach (KeyValuePair<string, string> ap in Track.SplitArtists(raw, null, ""))
            {
                string nm = (ap.Key ?? "").Trim();
                if (nm.Length > 0 && seen.Add(Taste.Key(nm)) && result.Count < maxCount)
                    result.Add(nm);
            }
        };
        foreach (string ta in Taste.ArtistNames(Math.Max(8, maxCount * 2)))
        {
            addToken(ta);
            if (result.Count >= maxCount) return result;
        }
        if (speedCandidates != null)
        {
            foreach (Track ct in speedCandidates)
            {
                if (ct == null) continue;
                foreach (KeyValuePair<string, string> ap in Track.SplitArtists(ct.Artist, ct.Artists, ct.ChannelId))
                {
                    string nm = (ap.Key ?? "").Trim();
                    if (nm.Length > 0 && seen.Add(Taste.Key(nm)) && result.Count < maxCount)
                        result.Add(nm);
                }
                if (result.Count >= maxCount) return result;
            }
        }
        foreach (Track lt in library)
        {
            if (lt == null) continue;
            addToken(lt.Artist);
            if (result.Count >= maxCount) return result;
        }
        return result;
    }

    internal void CacheArtistAvatar(string artistName, string avatarUrl, string channelId)
    {
        string key = Taste.Key(artistName);
        if (string.IsNullOrEmpty(key)) return;
        lock (artistAvatarSync)
        {
            if (!string.IsNullOrEmpty(avatarUrl))
                artistAvatarUrlCache[key] = avatarUrl;
            else if (!artistAvatarUrlCache.ContainsKey(key))
                artistAvatarUrlCache[key] = "";
            if (!string.IsNullOrEmpty(channelId) && channelId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
                artistChannelIdCache[key] = channelId;
        }
        if (!string.IsNullOrEmpty(avatarUrl))
            ArtLoader.Prefetch("url:" + avatarUrl);
    }

    internal string ResolveCachedArtistAvatar(string artistName, string channelIdHint, out string resolvedChId, out bool isResolving, bool allowNetworkFetch = true)
    {
        resolvedChId = channelIdHint ?? "";
        isResolving = false;
        string key = Taste.Key(artistName);
        if (string.IsNullOrEmpty(key)) return null;

        lock (artistAvatarSync)
        {
            string cachedCh;
            if (artistChannelIdCache.TryGetValue(key, out cachedCh) && !string.IsNullOrEmpty(cachedCh) &&
                (string.IsNullOrEmpty(resolvedChId) || resolvedChId == "UC_ARTIST"))
                resolvedChId = cachedCh;

            string cachedAv;
            if (artistAvatarUrlCache.TryGetValue(key, out cachedAv))
                return string.IsNullOrEmpty(cachedAv) ? null : cachedAv;
        }

        // Check in-memory Home sections & Artist discography before spawning network work
        foreach (HomeSection hs in homeSections)
        {
            if (hs == null) continue;
            if (hs.Ch != null && string.Equals(Taste.Key(hs.Name), key, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(hs.Ch.Avatar))
            {
                CacheArtistAvatar(artistName, hs.Ch.Avatar, hs.Ch.Id);
                if (!string.IsNullOrEmpty(hs.Ch.Id) && (string.IsNullOrEmpty(resolvedChId) || resolvedChId == "UC_ARTIST"))
                    resolvedChId = hs.Ch.Id;
                return hs.Ch.Avatar;
            }
            if (hs.SimilarItems != null)
            {
                foreach (DiscographyItem di in hs.SimilarItems)
                {
                    if (di != null && string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(Taste.Key(di.Title), key, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(di.ThumbUrl))
                    {
                        CacheArtistAvatar(artistName, di.ThumbUrl, di.BrowseId);
                        if (!string.IsNullOrEmpty(di.BrowseId) && (string.IsNullOrEmpty(resolvedChId) || resolvedChId == "UC_ARTIST"))
                            resolvedChId = di.BrowseId;
                        return di.ThumbUrl;
                    }
                }
            }
        }

        if (!allowNetworkFetch) return null;
        isResolving = true;
        QueueArtistAvatarResolve(artistName, resolvedChId == "UC_ARTIST" ? "" : resolvedChId);
        return null;
    }

    static bool IsAudienceOrSubsText(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        return text.IndexOf("monthly", StringComparison.OrdinalIgnoreCase) >= 0 ||
               text.IndexOf("audience", StringComparison.OrdinalIgnoreCase) >= 0 ||
               text.IndexOf("subscriber", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    internal bool HasCachedArtistAudience(string artistName)
    {
        string key = Taste.Key(artistName);
        if (string.IsNullOrEmpty(key)) return false;
        lock (artistAvatarSync)
            return artistAudienceCache.ContainsKey(key);
    }

    internal string ResolveCachedArtistAudience(string artistName, string channelIdHint)
    {
        string key = Taste.Key(artistName);
        if (string.IsNullOrEmpty(key)) return "";
        lock (artistAvatarSync)
        {
            string cachedAud;
            if (artistAudienceCache.TryGetValue(key, out cachedAud))
                return cachedAud ?? "";
        }

        string found = "";
        if (homeSections != null)
        {
            for (int i = 0; i < homeSections.Count; i++)
            {
                HomeSection hs = homeSections[i];
                if (hs == null) continue;
                if (hs.Ch != null && string.Equals(Taste.Key(hs.Name), key, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrEmpty(hs.Ch.Subs) && IsAudienceOrSubsText(hs.Ch.Subs))
                    {
                        found = hs.Ch.Subs;
                        break;
                    }
                }
            }
        }
        if (string.IsNullOrEmpty(found) && liveHomeSections != null)
        {
            for (int i = 0; i < liveHomeSections.Count; i++)
            {
                HomeSectionData sec = liveHomeSections[i];
                if (sec == null || sec.Cards == null) continue;
                for (int j = 0; j < sec.Cards.Count; j++)
                {
                    DiscographyItem di = sec.Cards[j];
                    if (di == null) continue;
                    bool isMatch = string.Equals(Taste.Key(di.Title), key, StringComparison.OrdinalIgnoreCase) ||
                                   (!string.IsNullOrEmpty(channelIdHint) && channelIdHint != "UC_ARTIST" &&
                                    string.Equals(di.BrowseId, channelIdHint, StringComparison.OrdinalIgnoreCase));
                    if (isMatch && IsAudienceOrSubsText(di.Section))
                    {
                        found = di.Section;
                        break;
                    }
                }
                if (!string.IsNullOrEmpty(found)) break;
            }
        }
        if (string.IsNullOrEmpty(found))
        {
            CacheEntry ce = (!string.IsNullOrEmpty(channelIdHint) && channelIdHint != "UC_ARTIST")
                ? WebCache.Get(WebCache.ArtistKey(channelIdHint, true))
                : null;
            if (ce == null || ce.Info == null)
                ce = WebCache.Get(WebCache.ArtistKey(artistName, false));
            if (ce != null && ce.Info != null)
                found = !string.IsNullOrEmpty(ce.Info.Audience) ? ce.Info.Audience : (ce.Info.Subs ?? "");
        }
        if (!string.IsNullOrEmpty(found))
        {
            lock (artistAvatarSync)
                artistAudienceCache[key] = found;
        }
        return found ?? "";
    }

    internal void PopulateArtistCardAvatar(ShelfCard sc, string artistName, string channelIdHint, bool allowNetworkFetch = true)
    {
        if (sc == null) return;
        string resolvedChId;
        bool isResolving;
        string av = ResolveCachedArtistAvatar(artistName, channelIdHint, out resolvedChId, out isResolving, allowNetworkFetch);
        if (!string.IsNullOrEmpty(resolvedChId) && resolvedChId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
            sc.BrowseId = resolvedChId;
        else if (string.IsNullOrEmpty(sc.BrowseId))
            sc.BrowseId = "UC_ARTIST";
        sc.ImgKey = !string.IsNullOrEmpty(av) ? ("url:" + av) : null;
        sc.ImgPending = isResolving;
    }

    void QueueArtistAvatarResolve(string artistName, string channelIdHint)
    {
        string key = Taste.Key(artistName);
        if (string.IsNullOrEmpty(key)) return;
        lock (artistAvatarSync)
        {
            if ((artistAvatarUrlCache.ContainsKey(key) && artistAudienceCache.ContainsKey(key)) ||
                artistAvatarPending.Contains(key))
                return;
            artistAvatarPending.Add(key);
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            string foundAvatar = "";
            string foundId = channelIdHint ?? "";
            string foundAudience = "";
            try
            {
                ArtistInfo aInfo = new ArtistInfo();
                MetrolistBrowse.FetchArtistBrowse(foundId, artistName, aInfo, null);
                if (string.IsNullOrEmpty(aInfo.Avatar) && !string.IsNullOrEmpty(foundId))
                {
                    ArtistInfo fallbackInfo = new ArtistInfo();
                    MetrolistBrowse.FetchArtistBrowse("", artistName, fallbackInfo, null);
                    if (!string.IsNullOrEmpty(fallbackInfo.Avatar)) aInfo = fallbackInfo;
                    else
                    {
                        if (string.IsNullOrEmpty(aInfo.Id) && !string.IsNullOrEmpty(fallbackInfo.Id)) aInfo.Id = fallbackInfo.Id;
                        if (string.IsNullOrEmpty(aInfo.Audience) && !string.IsNullOrEmpty(fallbackInfo.Audience)) aInfo.Audience = fallbackInfo.Audience;
                        if (string.IsNullOrEmpty(aInfo.Subs) && !string.IsNullOrEmpty(fallbackInfo.Subs)) aInfo.Subs = fallbackInfo.Subs;
                    }
                }
                foundAvatar = aInfo.Avatar ?? "";
                foundAudience = !string.IsNullOrEmpty(aInfo.Audience) ? aInfo.Audience : (aInfo.Subs ?? "");
                if (!string.IsNullOrEmpty(aInfo.Id)) foundId = aInfo.Id;
            }
            catch { }
            finally
            {
                lock (artistAvatarSync)
                {
                    artistAvatarPending.Remove(key);
                    if (!artistAvatarUrlCache.ContainsKey(key) || !string.IsNullOrEmpty(foundAvatar))
                        artistAvatarUrlCache[key] = foundAvatar;
                    artistAudienceCache[key] = foundAudience;
                    if (!string.IsNullOrEmpty(foundId) && foundId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
                        artistChannelIdCache[key] = foundId;
                }
                if (!string.IsNullOrEmpty(foundAvatar))
                    ArtLoader.Prefetch("url:" + foundAvatar);
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (list != null && (view == ViewKind.Home || view == ViewKind.Stats || view == ViewKind.Browse))
                            {
                                string newKey = !string.IsNullOrEmpty(foundAvatar) ? ("url:" + foundAvatar) : null;
                                bool any = false;
                                for (int ri = 0; ri < list.Rows.Count; ri++)
                                {
                                    Row r = list.Rows[ri];
                                    if (r == null) continue;
                                    if (r.IsHeader && r.ImgPending && string.Equals(r.Head, artistName, StringComparison.OrdinalIgnoreCase))
                                    {
                                        if (newKey != null) r.HeaderImgKey = newKey;
                                        r.ImgPending = false;
                                        any = true;
                                    }
                                    if (r.IsYTItem && r.YTItem != null && r.YTItem.Kind == 3)
                                    {
                                        ShelfCard tagSc = r.Tag as ShelfCard;
                                        bool matchesYt = (tagSc != null && string.Equals(tagSc.Artist, artistName, StringComparison.OrdinalIgnoreCase)) ||
                                                         string.Equals(r.YTItem.Artist, artistName, StringComparison.OrdinalIgnoreCase) ||
                                                         string.Equals(r.YTItem.Title, artistName, StringComparison.OrdinalIgnoreCase);
                                        if (matchesYt)
                                        {
                                            if (newKey != null && r.YTItem.ThumbUrl != newKey)
                                            {
                                                r.YTItem.ThumbUrl = newKey;
                                                any = true;
                                            }
                                            if (tagSc != null && (tagSc.ImgPending || (newKey != null && tagSc.ImgKey != newKey)))
                                            {
                                                if (newKey != null) tagSc.ImgKey = newKey;
                                                tagSc.ImgPending = false;
                                                any = true;
                                            }
                                        }
                                    }
                                    if (r.Cards != null)
                                    {
                                        for (int ci = 0; ci < r.Cards.Count; ci++)
                                        {
                                            ShelfCard sc = r.Cards[ci];
                                            if (sc == null) continue;
                                            bool matchesArtist = string.Equals(sc.Title, artistName, StringComparison.OrdinalIgnoreCase) ||
                                                                 string.Equals(sc.Artist, artistName, StringComparison.OrdinalIgnoreCase);
                                            if (!matchesArtist) continue;
                                            if (sc.ImgPending)
                                            {
                                                if (newKey != null) sc.ImgKey = newKey;
                                                sc.ImgPending = false;
                                                any = true;
                                            }
                                            if (sc.IsCircle && !string.IsNullOrEmpty(foundAudience) && string.IsNullOrEmpty(sc.Sub))
                                            {
                                                sc.Sub = foundAudience;
                                                any = true;
                                            }
                                        }
                                    }
                                    if (r.SpeedDialArtists != null)
                                    {
                                        for (int si = 0; si < r.SpeedDialArtists.Count; si++)
                                        {
                                            ShelfCard sc = r.SpeedDialArtists[si];
                                            if (sc != null && sc.ImgPending && (string.Equals(sc.Title, artistName, StringComparison.OrdinalIgnoreCase) || string.Equals(sc.Artist, artistName, StringComparison.OrdinalIgnoreCase)))
                                            {
                                                if (newKey != null) sc.ImgKey = newKey;
                                                sc.ImgPending = false;
                                                any = true;
                                            }
                                        }
                                    }
                                }
                                if (browseStaticCards != null)
                                {
                                    for (int bi = 0; bi < browseStaticCards.Count; bi++)
                                    {
                                        ShelfCard bc = browseStaticCards[bi];
                                        if (bc != null && bc.IsCircle &&
                                            (string.Equals(bc.Artist, artistName, StringComparison.OrdinalIgnoreCase) ||
                                             string.Equals(bc.Title, artistName, StringComparison.OrdinalIgnoreCase)))
                                        {
                                            if (newKey != null && bc.ImgKey != newKey) bc.ImgKey = newKey;
                                            bc.ImgPending = false;
                                        }
                                    }
                                }
                                if (any)
                                {
                                    list.NotifyArtLoaded();
                                    list.Invalidate();
                                }
                            }
                            else if (list != null)
                            {
                                string newKey = !string.IsNullOrEmpty(foundAvatar) ? ("url:" + foundAvatar) : null;
                                PatchCachedHomeArtistAvatar(artistName, newKey, foundAudience);
                                list.Invalidate();
                            }
                        }));
                    }
                }
                catch { }
            }
        });
    }

    // seconds heard of the song that is being left: feeds the taste profile
    void RecordListen()
    {
        if (cur != null && listenSec > 0) Taste.Played(cur, listenSec, cur.Dur);
        listenSec = 0;
        MaybeRefreshHomeTasteInBackground();
    }

    void OnListHover(int idx)
    {
        hoverIdx = idx;
        hoverTimer.Stop();
        if (idx >= 0) hoverTimer.Start();
    }

    void OnHoverTimer(object sender, EventArgs e)
    {
        hoverTimer.Stop();
        // (nothing to prepare on hover any more: mpv opens the song itself when it is played)
    }
}
