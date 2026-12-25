using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    void BuildArtistRows(List<Row> rows, Func<Track, bool> match, out string countText)
    {
        countText = "";
            bool isHeroPlaceholder = artistLoading && artistTracks.Count == 0 && (artistDiscography == null || artistDiscography.Count == 0);
            Row ab = new Row();
            ab.Banner = true;
            ab.Hero = true;
            ab.Head = ArtistAliasService.GetDisplay(artistName, artistChannel);
            ab.Verified = artistVerified;
            ab.ImgKey = artistAvatar.Length > 0 ? "url:" + artistAvatar : (artistBanner.Length > 0 ? "url:" + artistBanner : null);
            ab.BannerImgKey = artistBanner.Length > 0 ? "url:" + artistBanner : (artistAvatar.Length > 0 ? "url:" + artistAvatar : null);
            ab.ImgPending = artistLoading && artistAvatar.Length == 0 && artistBanner.Length == 0;
            ab.AboutSubs = artistSubs;
            ab.AboutAudience = artistAudience;
            ab.IsHeroLoading = isHeroPlaceholder;
            ab.HeroSubscribed = IsArtistSubscribed();
            ab.HeroBlocked = !string.IsNullOrEmpty(artistName) && blockedArtists.Contains(artistName);
            ab.Sub = artistSubs.Length > 0 ? artistSubs : "Artist";
            rows.Add(ab);

            if (isHeroPlaceholder)
            {
                rows.Add(new Row { IsArtistLoadingSkeleton = true });
                countText = "";
                list.EmptyText = "";
                return;
            }

            List<Track> filtered = artistTracks.Where(match).Where(x => x != null).ToList();

            // Group discography items by their section title in order (Albums, Singles & EPs, Videos, Live performances, Featured on, Playlists by..., Fans might also like)
            List<string> secOrder = new List<string>();
            Dictionary<string, List<ShelfCard>> secCards = new Dictionary<string, List<ShelfCard>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> secMoreBrowse = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> secMoreParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ShelfCard latestCard = null;
            int latestYear = int.MinValue;

            if (artistDiscography != null && artistDiscography.Count > 0)
            {
                foreach (DiscographyItem di in artistDiscography)
                {
                    if (di == null || string.IsNullOrEmpty(di.Title)) continue;
                    string secTitle = !string.IsNullOrEmpty(di.Section) ? di.Section :
                                      (string.Equals(di.Type, "Single", StringComparison.OrdinalIgnoreCase) || string.Equals(di.Type, "EP", StringComparison.OrdinalIgnoreCase) ? "Singles & EPs" :
                                       (string.Equals(di.Type, "Video", StringComparison.OrdinalIgnoreCase) ? "Videos" :
                                        (string.Equals(di.Type, "Featured", StringComparison.OrdinalIgnoreCase) ? "Featured on" :
                                         (string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase) ? "Fans might also like" : "Albums"))));

                    List<ShelfCard> listForSec;
                    if (!secCards.TryGetValue(secTitle, out listForSec))
                    {
                        listForSec = new List<ShelfCard>();
                        secCards[secTitle] = listForSec;
                        secOrder.Add(secTitle);
                    }
                    if (!string.IsNullOrEmpty(di.MoreBrowseId) && !secMoreBrowse.ContainsKey(secTitle))
                    {
                        secMoreBrowse[secTitle] = di.MoreBrowseId;
                        secMoreParams[secTitle] = di.MoreParams ?? "";
                    }

                    string yrStr = di.Year > 0 ? di.Year.ToString() : "";
                    string imgKey = !string.IsNullOrEmpty(di.ThumbUrl) ? ("url:" + di.ThumbUrl) : null;
                    if (imgKey == null && !string.IsNullOrEmpty(di.BrowseId) && di.BrowseId.StartsWith("VID:"))
                        imgKey = "yt:" + di.BrowseId.Substring(4);

                    bool isWide = string.Equals(di.Type, "Video", StringComparison.OrdinalIgnoreCase) ||
                                  secTitle.IndexOf("Video", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  secTitle.IndexOf("Live", StringComparison.OrdinalIgnoreCase) >= 0;

                    string subTxt = yrStr;
                    if (string.Equals(di.Type, "Single", StringComparison.OrdinalIgnoreCase) || string.Equals(di.Type, "EP", StringComparison.OrdinalIgnoreCase))
                        subTxt = !string.IsNullOrEmpty(yrStr) ? yrStr : di.Type;
                    else if (isWide || string.Equals(di.Type, "Featured", StringComparison.OrdinalIgnoreCase))
                        subTxt = !string.IsNullOrEmpty(di.Artist) ? di.Artist : artistName;
                    else if (string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase))
                        subTxt = !string.IsNullOrEmpty(di.Artist) && !string.Equals(di.Artist, artistName, StringComparison.OrdinalIgnoreCase) ? di.Artist : "Artist";
                    else if (string.IsNullOrEmpty(subTxt))
                        subTxt = "Album";

                    bool isArtistCard = string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase) ||
                                        (!string.IsNullOrEmpty(di.BrowseId) && di.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));
                    ShelfCard card = new ShelfCard
                    {
                        Title = di.Title,
                        Sub = subTxt,
                        Artist = isArtistCard ? di.Title : artistName,
                        BrowseId = di.BrowseId ?? "",
                        ImgKey = imgKey,
                        IsWidescreen = isWide,
                        IsCircle = isArtistCard
                    };
                    listForSec.Add(card);

                    bool isRelease = !isArtistCard && !isWide &&
                                     (string.Equals(di.Type, "Album", StringComparison.OrdinalIgnoreCase) ||
                                      string.Equals(di.Type, "Single", StringComparison.OrdinalIgnoreCase) ||
                                      string.Equals(di.Type, "EP", StringComparison.OrdinalIgnoreCase)) &&
                                     (string.IsNullOrEmpty(di.Artist) || string.Equals(di.Artist, artistName, StringComparison.OrdinalIgnoreCase));
                    if (isRelease && di.Year > latestYear)
                    {
                        latestYear = di.Year;
                        string relSub = !string.IsNullOrEmpty(di.Type) && !string.IsNullOrEmpty(yrStr)
                            ? (di.Type + " \u2022 " + yrStr)
                            : (!string.IsNullOrEmpty(di.Type) ? di.Type : yrStr);
                        latestCard = new ShelfCard
                        {
                            Title = di.Title,
                            Sub = relSub,
                            Artist = artistName,
                            BrowseId = di.BrowseId ?? "",
                            ImgKey = imgKey
                        };
                    }
                }
            }

            if (secOrder.Count == 0 && artistTracks.Count > 0)
            {
                List<ShelfCard> albumCards = new List<ShelfCard>();
                List<ShelfCard> singleCards = new List<ShelfCard>();
                var groups = artistTracks
                    .Where(x => x != null && !string.IsNullOrEmpty(x.Album))
                    .GroupBy(x => x.Album)
                    .ToList();

                foreach (var grp in groups)
                {
                    string albumName = grp.Key;
                    Track first = grp.First();
                    int yr = grp.Max(x => x.Year);
                    string yrStr = yr > 0 ? yr.ToString() : "";

                    bool isSingle = grp.Count() <= 2 ||
                                    albumName.IndexOf("Single", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    albumName.IndexOf("EP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    string.Equals(albumName, first.Title, StringComparison.OrdinalIgnoreCase);

                    string kindLabel = isSingle ? "Single" : "Album";
                    ShelfCard sc = new ShelfCard
                    {
                        Title = albumName,
                        Artist = artistName,
                        ImgKey = first.Src,
                        Tracks = grp.ToList(),
                        Sub = !string.IsNullOrEmpty(yrStr) ? yrStr : kindLabel
                    };
                    if (isSingle) singleCards.Add(sc);
                    else albumCards.Add(sc);

                    if (yr > latestYear)
                    {
                        latestYear = yr;
                        latestCard = new ShelfCard
                        {
                            Title = albumName,
                            Artist = artistName,
                            ImgKey = first.Src,
                            Tracks = grp.ToList(),
                            Sub = !string.IsNullOrEmpty(yrStr) ? (kindLabel + " \u2022 " + yrStr) : kindLabel
                        };
                    }
                }
                if (albumCards.Count > 0) { secOrder.Add("Albums"); secCards["Albums"] = albumCards; }
                if (singleCards.Count > 0) { secOrder.Add("Singles & EPs"); secCards["Singles & EPs"] = singleCards; }
            }

            // 1. Latest release card (ArtistScreen.kt top content section)
            if (latestCard != null)
            {
                rows.Add(new Row { Head = "Latest release" });
                rows.Add(new Row { IsLatestRelease = true, LatestCard = latestCard });
            }

            // 2. Top tracks (up to 5 songs, clicking header opens full song list)
            if (filtered.Count > 0)
            {
                bool hasMoreTopTracks = filtered.Count > 5 || artistShown < artistPool.Count || artistToken != null;
                Row sh = new Row();
                sh.Head = "Top tracks";
                if (hasMoreTopTracks)
                {
                    sh.UseArrowIcon = true;
                    sh.HeaderClicked = delegate
                    {
                        artistItemsTitle = "Top tracks";
                        artistItemsIsSongs = true;
                        artistItemsLoading = false;
                        if (artistShown < artistPool.Count)
                        {
                            artistShown = artistPool.Count;
                            RebuildArtistTracks();
                        }
                        if (artistToken != null) FetchMoreArtist();
                        ClearSavedViewScroll(ViewKind.ArtistItems);
                        SetView(ViewKind.ArtistItems);
                    };
                }
                rows.Add(sh);

                int songsToShow = Math.Min(5, filtered.Count);
                for (int idx = 0; idx < songsToShow; idx++)
                {
                    rows.Add(new Row { T = filtered[idx] });
                }
            }

            // 3. Discography & related carousels (Albums, Singles & EPs, Videos, Live, Featured on, Fans might also like)
            foreach (string sTitle in secOrder)
            {
                List<ShelfCard> cardsList = secCards[sTitle];
                if (cardsList == null || cardsList.Count == 0) continue;
                string capSecTitle = sTitle;
                List<ShelfCard> capCards = cardsList;
                string moreBid = secMoreBrowse.ContainsKey(sTitle) ? secMoreBrowse[sTitle] : "";
                string morePrm = secMoreParams.ContainsKey(sTitle) ? secMoreParams[sTitle] : "";
                bool hasArrow = cardsList.Count > 3;

                Row secHdr = new Row
                {
                    Head = capSecTitle,
                    Sub = "",
                    UseArrowIcon = hasArrow
                };
                if (hasArrow)
                {
                    secHdr.HeaderClicked = delegate
                    {
                        artistItemsTitle = capSecTitle;
                        artistItemsIsSongs = false;
                        artistItemsCards = new List<ShelfCard>(capCards);
                        if (!string.IsNullOrEmpty(moreBid))
                        {
                            artistItemsLoading = true;
                            artistItemsCards.Clear();
                            int gen = ++artistItemsGen;
                            ClearSavedViewScroll(ViewKind.ArtistItems);
                            SetView(ViewKind.ArtistItems);
                            MetrolistBrowse.FetchArtistItems(moreBid, morePrm, capSecTitle, artistName, delegate(List<DiscographyItem> fullCards, List<OnlineItem> fullSongs)
                            {
                                try
                                {
                                    BeginInvoke(new Action(delegate
                                    {
                                        if (gen != artistItemsGen) return;
                                        artistItemsLoading = false;
                                        if (fullCards != null && fullCards.Count > 0)
                                        {
                                            List<ShelfCard> built = new List<ShelfCard>();
                                            bool isWideSec = capSecTitle.IndexOf("Video", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                             capSecTitle.IndexOf("Live", StringComparison.OrdinalIgnoreCase) >= 0;
                                            foreach (DiscographyItem fdi in fullCards)
                                            {
                                                string yrS = fdi.Year > 0 ? fdi.Year.ToString() : "";
                                                string ik = !string.IsNullOrEmpty(fdi.ThumbUrl) ? ("url:" + fdi.ThumbUrl) : null;
                                                if (ik == null && !string.IsNullOrEmpty(fdi.BrowseId) && fdi.BrowseId.StartsWith("VID:"))
                                                    ik = "yt:" + fdi.BrowseId.Substring(4);
                                                if (ik != null) ArtLoader.Prefetch(ik);
                                                bool isArtistCard = string.Equals(fdi.Type, "Artist", StringComparison.OrdinalIgnoreCase) ||
                                                                    (!string.IsNullOrEmpty(fdi.BrowseId) && fdi.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));
                                                built.Add(new ShelfCard
                                                {
                                                    Title = fdi.Title,
                                                    Sub = !string.IsNullOrEmpty(yrS) ? yrS : (!string.IsNullOrEmpty(fdi.Artist) ? fdi.Artist : fdi.Type),
                                                    Artist = isArtistCard ? fdi.Title : artistName,
                                                    BrowseId = fdi.BrowseId ?? "",
                                                    ImgKey = ik,
                                                    IsWidescreen = isWideSec || string.Equals(fdi.Type, "Video", StringComparison.OrdinalIgnoreCase),
                                                    IsCircle = isArtistCard
                                                });
                                            }
                                            artistItemsCards = built;
                                        }
                                        else
                                        {
                                            artistItemsCards = new List<ShelfCard>(capCards);
                                        }
                                        if (view == ViewKind.ArtistItems) RefreshList(false);
                                    }));
                                }
                                catch { }
                            });
                        }
                        else
                        {
                            artistItemsLoading = false;
                            ClearSavedViewScroll(ViewKind.ArtistItems);
                            SetView(ViewKind.ArtistItems);
                        }
                    };
                }
                rows.Add(secHdr);
                rows.Add(new Row
                {
                    IsCardShelf = true,
                    Cards = capCards
                });
            }

            // 4. Bottom About photo card (ArtistAboutCard from ArtistScreen.kt, shown when info exists)
            if (!artistLoading &&
                (!string.IsNullOrEmpty(artistBio) || !string.IsNullOrEmpty(artistAudience) ||
                 !string.IsNullOrEmpty(artistSubs) || !string.IsNullOrEmpty(artistViewCount)))
            {
                string aboutImgKey = !string.IsNullOrEmpty(artistBanner) ? ("url:" + artistBanner)
                                   : (!string.IsNullOrEmpty(artistAvatar) ? ("url:" + artistAvatar) : null);
                rows.Add(new Row
                {
                    IsAboutRow = true,
                    Head = ArtistAliasService.GetDisplay(artistName, artistChannel),
                    AboutSubs = artistSubs,
                    AboutAudience = artistAudience,
                    AboutViewCount = artistViewCount,
                    AboutBio = artistBio,
                    AboutImageKey = aboutImgKey
                });
            }

            countText = "";
        list.EmptyText = artistErr.Length > 0 ? artistErr : "No songs found.";
    }

    void BuildArtistItemsRows(List<Row> rows, Func<Track, bool> match, out string countText)
    {
            if (artistItemsIsSongs)
            {
                List<Track> filtered = artistTracks.Where(match).Where(x => x != null).ToList();

                for (int idx = 0; idx < filtered.Count; idx++)
                    rows.Add(new Row { T = filtered[idx] });

                countText = filtered.Count + " songs";
                list.EmptyText = artistErr.Length > 0 ? artistErr : "No songs found.";
            }
            else
            {
                if (artistItemsCards != null && artistItemsCards.Count > 0)
                {
                    rows.Add(new Row
                    {
                        IsCardGrid = true,
                        Cards = artistItemsCards
                    });
                }
                countText = artistItemsCards != null ? (artistItemsCards.Count + " items") : "";
                list.EmptyText = artistItemsLoading ? "Loading..." : "No items found.";
            }
    }
}
