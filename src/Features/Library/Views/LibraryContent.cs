using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

// 1:1 port of ui/screens/LibraryContent.kt, LibraryMixScreen.kt, AutoPlaylistScreen.kt & LocalPlaylistScreen.kt
partial class AppWindow
{
    string GetCollectionCoverPath(string key, Playlist userPl)
    {
        if (userPl != null) return userPl.CoverPath;
        if (string.IsNullOrEmpty(key)) return null;
        string p;
        return autoPlaylistCovers.TryGetValue(key, out p) ? p : null;
    }

    string GetCollectionCoverImgKey(string key, Playlist userPl, List<Track> tracks)
    {
        string custom = GetCollectionCoverPath(key, userPl);
        if (!string.IsNullOrEmpty(custom) && File.Exists(custom))
            return "img:" + custom;
        if (userPl != null && !string.IsNullOrEmpty(userPl.RemoteThumbUrl))
            return "url:" + userPl.RemoteThumbUrl;
        if (userPl != null && tracks != null && tracks.Count > 0 && !string.IsNullOrEmpty(tracks[0].Src))
            return tracks[0].Src;
        return null;
    }

    string[] GetCollectionCoverCollageKeys(string key, Playlist userPl, List<Track> tracks)
    {
        string custom = GetCollectionCoverPath(key, userPl);
        if (!string.IsNullOrEmpty(custom) && File.Exists(custom))
            return null;
        if (userPl == null || tracks == null || tracks.Count == 0)
            return null;
        List<string> keys = new List<string>(4);
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tracks.Count && keys.Count < 4; i++)
        {
            Track tr = tracks[i];
            if (tr == null || string.IsNullOrEmpty(tr.Src)) continue;
            if (!seen.Add(tr.Src)) continue;
            ArtLoader.Prefetch(tr.Src);
            keys.Add(tr.Src);
        }
        return keys.Count > 0 ? keys.ToArray() : null;
    }

    void SaveCollectionCoverImage(string key, Playlist userPl, string sourceFile)
    {
        if (string.IsNullOrEmpty(sourceFile) || !File.Exists(sourceFile)) return;
        try
        {
            string coversDir = Path.Combine(AppDir(), "covers");
            if (!Directory.Exists(coversDir)) Directory.CreateDirectory(coversDir);
            string safeName = "cover_" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".png";
            string outPath = Path.Combine(coversDir, safeName);
            using (Image src = Image.FromFile(sourceFile))
            {
                int side = Math.Min(src.Width, src.Height);
                int sx = (src.Width - side) / 2;
                int sy = (src.Height - side) / 2;
                int outSide = Math.Min(512, side);
                using (Bitmap dst = new Bitmap(outSide, outSide, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(dst))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.DrawImage(src, new Rectangle(0, 0, outSide, outSide), new Rectangle(sx, sy, side, side), GraphicsUnit.Pixel);
                    }
                    dst.Save(outPath, ImageFormat.Png);
                }
            }
            string oldCover = GetCollectionCoverPath(key, userPl);
            if (!string.IsNullOrEmpty(oldCover)) ArtLoader.InvalidateKey("img:" + oldCover);
            ArtLoader.InvalidateKey("img:" + outPath);
            if (userPl != null)
            {
                userPl.CoverPath = outPath;
                SavePlaylists();
            }
            else if (!string.IsNullOrEmpty(key))
            {
                autoPlaylistCovers[key] = outPath;
                SaveAutoPlaylistCovers();
            }
            RefreshList(true);
        }
        catch (Exception ex)
        {
            M3DialogForm.ShowAlert(this, "Cover Error", "Could not load image: " + ex.Message);
        }
    }

    void ClearCollectionCoverImage(string key, Playlist userPl)
    {
        string oldCover = GetCollectionCoverPath(key, userPl);
        if (!string.IsNullOrEmpty(oldCover)) ArtLoader.InvalidateKey("img:" + oldCover);
        if (userPl != null)
        {
            userPl.CoverPath = null;
            SavePlaylists();
        }
        else if (!string.IsNullOrEmpty(key))
        {
            autoPlaylistCovers.Remove(key);
            SaveAutoPlaylistCovers();
        }
        RefreshList(true);
    }

    List<Track> CollectUniqueTracks(IEnumerable<Track> source, Func<Track, bool> pred)
    {
        List<Track> res = new List<Track>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (source == null) return res;
        foreach (Track t in source)
        {
            if (t == null || string.IsNullOrEmpty(t.Src)) continue;
            if (!seen.Add(t.Src)) continue;
            if (pred == null || pred(t)) res.Add(t);
        }
        return res;
    }

    List<Track> CollectPlaylistTracks(Playlist pl)
    {
        List<Track> res = new List<Track>();
        if (pl == null || pl.Paths == null) return res;
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string p in pl.Paths)
        {
            Track t = ResolveTrackByKey(p);
            if (t != null && !string.IsNullOrEmpty(t.Src) && seen.Add(t.Src))
                res.Add(t);
        }
        return res;
    }

    List<Track> CollectAllLibraryTracks(Func<Track, bool> pred)
    {
        List<Track> pool = new List<Track>();
        if (playlists != null)
        {
            foreach (Playlist pl in playlists)
                pool.AddRange(CollectPlaylistTracks(pl));
        }
        pool.AddRange(onlineAll.Values.Where(x => x != null && !string.IsNullOrEmpty(x.VideoId) && (dlMap.ContainsKey(x.VideoId) || cacheMap.ContainsKey(x.VideoId))));
        pool.AddRange(library);
        return CollectUniqueTracks(pool, pred);
    }

    void OpenLibraryCollection(string key, string title, IK icon, int artStyle, Playlist userPl)
    {
        colKey = key ?? "";
        colTitle = string.IsNullOrEmpty(title) ? "Playlist" : title;
        colIcon = icon;
        colArtStyle = artStyle;
        colPlaylist = userPl;
        colSortIdx = 0;
        colSortDesc = true;
        colReorderMode = false;
        colSearchOpen = false;
        if (userPl != null && !string.IsNullOrEmpty(userPl.RemoteBrowseId))
            EnsureSyncedPlaylistTracksLoaded(userPl);
        colSearchQuery = "";
        backView = (view == ViewKind.Home || view == ViewKind.Playlists || view == ViewKind.Search) ? view : ViewKind.Playlists;
        HidePlayer();
        ClearSavedViewScroll(ViewKind.Collection);
        SetView(ViewKind.Collection);
    }

    ShelfCard TryBuildPinnedCollectionCard(string pinKey)
    {
        if (string.IsNullOrEmpty(pinKey) || !pinKey.StartsWith("col:", StringComparison.OrdinalIgnoreCase))
            return null;
        string colK = pinKey.Substring(4);
        if (string.IsNullOrEmpty(colK) || hiddenHomeItems.Contains(pinKey))
            return null;

        string title = null;
        IK icon = IK.List;
        int artStyle = 5;
        Playlist userPl = null;

        if (string.Equals(colK, "liked", StringComparison.OrdinalIgnoreCase))
        {
            title = "Liked";
            icon = IK.HeartFill;
            artStyle = 0;
        }
        else if (string.Equals(colK, "downloaded", StringComparison.OrdinalIgnoreCase))
        {
            title = "Downloaded";
            icon = IK.Download;
            artStyle = 1;
        }
        else if (string.Equals(colK, "top100", StringComparison.OrdinalIgnoreCase))
        {
            title = "My top 100";
            icon = IK.TrendingUp;
            artStyle = 2;
        }
        else if (string.Equals(colK, "cached", StringComparison.OrdinalIgnoreCase))
        {
            title = "Cached";
            icon = IK.Cached;
            artStyle = 3;
        }
        else if (string.Equals(colK, "uploaded", StringComparison.OrdinalIgnoreCase))
        {
            title = "Uploaded";
            icon = IK.CloudUpload;
            artStyle = 4;
        }
        else if (colK.StartsWith("pl:", StringComparison.OrdinalIgnoreCase))
        {
            string plName = colK.Substring(3);
            if (playlists != null)
            {
                for (int i = 1; i < playlists.Count; i++)
                {
                    if (playlists[i] != null && string.Equals(playlists[i].Name, plName, StringComparison.OrdinalIgnoreCase))
                    {
                        userPl = playlists[i];
                        title = userPl.Name;
                        break;
                    }
                }
            }
            if (userPl == null) return null;
        }
        else
        {
            return null;
        }

        List<Track> trks = userPl != null ? CollectPlaylistTracks(userPl) : ResolveCollectionTracks(colK, null, 0);
        string imgKey = GetCollectionCoverImgKey(colK, userPl, trks);
        string[] collageKeys = GetCollectionCoverCollageKeys(colK, userPl, trks);
        return new ShelfCard
        {
            Title = title,
            Sub = trks.Count + (trks.Count == 1 ? " song" : " songs"),
            ImgKey = imgKey,
            CollageImgKeys = collageKeys,
            ArtStyle = artStyle,
            FallbackIcon = icon,
            PinKey = pinKey,
            CollectionKey = colK,
            PlRef = userPl,
            Tracks = trks,
            IsCircle = false
        };
    }

    static string MakeArtistPinKey(string name, string channelId)
    {
        return "art:" + Uri.EscapeDataString(channelId ?? "") + "~" + Uri.EscapeDataString(name ?? "");
    }

    static void ParseArtistPinKey(string pinKey, out string channelId, out string name)
    {
        channelId = "";
        name = "";
        if (string.IsNullOrEmpty(pinKey) || !pinKey.StartsWith("art:", StringComparison.OrdinalIgnoreCase)) return;
        string rest = pinKey.Substring(4);
        int sep = rest.IndexOf('~');
        if (sep < 0)
        {
            name = Uri.UnescapeDataString(rest);
            return;
        }
        channelId = Uri.UnescapeDataString(rest.Substring(0, sep));
        name = Uri.UnescapeDataString(rest.Substring(sep + 1));
    }

    string FindPinnedArtistKey(string name, string channelId)
    {
        for (int i = 0; i < pinnedSpeedDialOrder.Count; i++)
        {
            string pKey = pinnedSpeedDialOrder[i];
            if (string.IsNullOrEmpty(pKey) || !pKey.StartsWith("art:", StringComparison.OrdinalIgnoreCase)) continue;
            string pkCh, pkName;
            ParseArtistPinKey(pKey, out pkCh, out pkName);
            if ((!string.IsNullOrEmpty(channelId) && !string.IsNullOrEmpty(pkCh) && string.Equals(pkCh, channelId, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(name) && string.Equals(pkName, name, StringComparison.OrdinalIgnoreCase)))
                return pKey;
        }
        return null;
    }

    void ToggleArtistSpeedDialPin(string name, string channelId, string imgKey)
    {
        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(channelId)) return;
        string existing = FindPinnedArtistKey(name, channelId);
        if (!string.IsNullOrEmpty(existing))
        {
            pinnedSpeedDial.Remove(existing);
            for (int i = pinnedSpeedDialOrder.Count - 1; i >= 0; i--)
                if (string.Equals(pinnedSpeedDialOrder[i], existing, StringComparison.OrdinalIgnoreCase))
                    pinnedSpeedDialOrder.RemoveAt(i);
        }
        else
        {
            string key = MakeArtistPinKey(name, channelId);
            pinnedSpeedDial.Add(key);
            pinnedSpeedDialOrder.Insert(0, key);
        }
        InvalidateHomeRowsCache();
        SaveSettings();
        RefreshList(true);
    }

    ShelfCard TryBuildPinnedArtistCard(string pinKey)
    {
        string chId, name;
        ParseArtistPinKey(pinKey, out chId, out name);
        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(chId)) return null;
        if (IsHomeCardHidden(chId, name)) return null;
        ShelfCard card = new ShelfCard
        {
            Title = ArtistAliasService.GetDisplay(name, chId),
            Artist = name,
            BrowseId = !string.IsNullOrEmpty(chId) ? chId : "UC_ARTIST",
            PinKey = pinKey,
            IsCircle = true
        };
        PopulateArtistCardAvatar(card, name, !string.IsNullOrEmpty(chId) ? chId : "UC_ARTIST");
        return card;
    }

    List<ShelfCard> BuildPinnedSpeedDialCards(bool includePinnedTracks)
    {
        List<ShelfCard> res = new List<ShelfCard>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < pinnedSpeedDialOrder.Count; i++)
        {
            string pKey = pinnedSpeedDialOrder[i];
            if (string.IsNullOrEmpty(pKey) || !seen.Add(pKey)) continue;
            if (pKey.StartsWith("col:", StringComparison.OrdinalIgnoreCase))
            {
                ShelfCard colCard = TryBuildPinnedCollectionCard(pKey);
                if (colCard != null) res.Add(colCard);
            }
            else if (pKey.StartsWith("art:", StringComparison.OrdinalIgnoreCase))
            {
                ShelfCard artCard = TryBuildPinnedArtistCard(pKey);
                if (artCard != null) res.Add(artCard);
            }
            else if (includePinnedTracks)
            {
                Track pt;
                if ((onlineAll.TryGetValue(pKey, out pt) || byPath.TryGetValue(pKey, out pt)) && pt != null && !IsHomeItemHidden(pt))
                {
                    res.Add(new ShelfCard
                    {
                        Title = pt.Title ?? "",
                        Sub = pt.ArtistShown,
                        Artist = pt.ArtistShown,
                        ImgKey = pt.Src,
                        PinKey = pt.Src,
                        Tracks = new List<Track> { pt },
                        IsCircle = false
                    });
                }
            }
        }
        return res;
    }

    List<Track> ResolveCollectionTracks(string key, Playlist userPl, int topPeriodIdx)
    {
        if (userPl != null) return CollectPlaylistTracks(userPl);
        if (string.Equals(key, "liked", StringComparison.OrdinalIgnoreCase))
        {
            List<Track> likedTracks = playlists.Count > 0 ? CollectPlaylistTracks(playlists[0]) : new List<Track>();
            if (likedTracks.Count == 0 && likedSet.Count > 0)
            {
                List<Track> ltPool = new List<Track>();
                foreach (string lk in likedSet)
                {
                    Track t = ResolveTrackByKey(lk);
                    if (t != null) ltPool.Add(t);
                }
                likedTracks = CollectUniqueTracks(ltPool, null);
            }
            return likedTracks;
        }
        if (string.Equals(key, "downloaded", StringComparison.OrdinalIgnoreCase))
        {
            return CollectUniqueTracks(
                onlineAll.Values.Where(x => x != null && !string.IsNullOrEmpty(x.VideoId) && dlMap.ContainsKey(x.VideoId)), null);
        }
        if (string.Equals(key, "top100", StringComparison.OrdinalIgnoreCase))
        {
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            long sinceTs = 0;
            if (topPeriodIdx == 1) sinceTs = Math.Max(0, now - 86400L);
            else if (topPeriodIdx == 2) sinceTs = Math.Max(0, now - 7L * 86400L);
            else if (topPeriodIdx == 3) sinceTs = Math.Max(0, now - 30L * 86400L);
            else if (topPeriodIdx == 4) sinceTs = Math.Max(0, now - 365L * 86400L);
            int totalUnique;
            List<Taste.StatEntry> stats = Taste.SongStats(sinceTs, 100, out totalUnique);
            List<Track> topPool = new List<Track>();
            foreach (Taste.StatEntry se in stats)
            {
                Track t = ResolveTrackByKey(se.Key);
                if (t != null) topPool.Add(t);
            }
            return CollectUniqueTracks(topPool, null);
        }
        if (string.Equals(key, "cached", StringComparison.OrdinalIgnoreCase))
        {
            return CollectUniqueTracks(
                onlineAll.Values.Where(x => x != null && !string.IsNullOrEmpty(x.VideoId) && cacheMap.ContainsKey(x.VideoId)), null);
        }
        if (string.Equals(key, "uploaded", StringComparison.OrdinalIgnoreCase))
        {
            return CollectUniqueTracks(library, null);
        }
        return new List<Track>();
    }

    void OpenCollectionEditCover()
    {
        if (view != ViewKind.Collection) return;
        string path = GetCollectionCoverPath(colKey, colPlaylist);
        bool hasCustom = !string.IsNullOrEmpty(path) && File.Exists(path);
        string keySnap = colKey;
        Playlist plSnap = colPlaylist;
        EnsureEditCoverOverlay().ShowDialogOverlay(
            this,
            hasCustom,
            delegate
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "Choose Playlist Cover Image";
                    ofd.Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                        SaveCollectionCoverImage(keySnap, plSnap, ofd.FileName);
                }
            },
            delegate { ClearCollectionCoverImage(keySnap, plSnap); });
    }

    DrawerActionGroup BuildUploadedActionsGroup()
    {
        DrawerActionGroup gUp = new DrawerActionGroup();
        gUp.Items.Add(new DrawerActionItem
        {
            Icon = IK.Folder,
            Title = "Add music folder...",
            OnClick = delegate { AddFolderDialog(); }
        });
        gUp.Items.Add(new DrawerActionItem
        {
            Icon = IK.Note,
            Title = "Add audio files...",
            OnClick = delegate { AddAudioFilesDialog(); }
        });
        if (folders.Count > 0)
        {
            gUp.Items.Add(new DrawerActionItem
            {
                Icon = IK.Sparkle,
                Title = "Manage watched folders (" + folders.Count + ")",
                OnClick = delegate { OpenManageLocalFoldersDrawer(); }
            });
        }
        return gUp;
    }

    void OpenUploadedAddMusicMenu()
    {
        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = "Uploaded",
            Subtitle = "Offline music folders & files",
            ImgKey = GetCollectionCoverImgKey("uploaded", null, CollectUniqueTracks(library, null)) ?? "",
            ArtStyle = 4,
            FallbackIcon = IK.CloudUpload
        };
        m.Groups.Add(BuildUploadedActionsGroup());
        EnsureExpressiveDrawer().ShowDrawer(this, m);
    }
}
