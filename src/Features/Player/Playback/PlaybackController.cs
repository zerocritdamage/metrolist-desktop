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
    //  Playback
    // ===============================================================
    bool applyingRemoteListenTogether = false;

    bool IsListenTogetherGuest()
    {
        return ListenTogetherService.IsConnected && !ListenTogetherService.IsHost;
    }

    bool BlockGuestSongChange()
    {
        if (!IsListenTogetherGuest() || applyingRemoteListenTogether) return false;
        if (undoSnackbar != null)
            undoSnackbar.ShowMessage("Only the host can change songs in Listen Together", null, 2800);
        return true;
    }

    static int FindTrackInList(List<Track> items, Track target)
    {
        if (items == null || target == null) return -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (Track.SameIdentity(items[i], target)) return i;
        }
        return -1;
    }

    void SyncHostQueueIfNeeded()
    {
        if (ListenTogetherService.IsConnected && ListenTogetherService.IsHost && ListenTogetherService.GetConnectedUserCount() > 1)
            ListenTogetherService.BroadcastQueueSync(queue, false);
    }

    int lastGuestRateToastTick = 0;

    void ShowGuestRateLimitToast(string msg)
    {
        if (undoSnackbar == null || string.IsNullOrEmpty(msg)) return;
        int now = Environment.TickCount;
        if (unchecked(now - lastGuestRateToastTick) < 1500) return;
        lastGuestRateToastTick = now;
        undoSnackbar.ShowMessage(msg, null, 2000);
    }

    void GuestRequestTrack(Track target)
    {
        if (target != null && cur != null && Track.SameIdentity(target, cur))
            return;
        if (target != null && target.IsOnline && !string.IsNullOrEmpty(target.VideoId))
        {
            if (!ListenTogetherService.SuggestTrackToRoom(target))
            {
                ShowGuestRateLimitToast("Wait a moment before changing songs");
                return;
            }
            if (undoSnackbar != null)
            {
                string hdr = ListenTogetherService.EffectiveSongVotingEnabled
                    ? "Voted for next song"
                    : "Playing for the room";
                undoSnackbar.ShowTrackNotification(hdr, target, null, 2800, null);
            }
            if (ListenTogetherService.EffectiveSongVotingEnabled)
            {
                if (list != null && list.Visible) list.Invalidate();
                if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
                if (playerView != null && playerView.Visible) playerView.Invalidate();
                if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
            }
        }
        else if (undoSnackbar != null)
        {
            undoSnackbar.ShowMessage("Only online tracks can be suggested in Listen Together", null, 2800);
        }
    }

    void StartQueue(List<Track> tracks, int start, bool shuffleNow)
    {
        StartQueue(tracks, start, shuffleNow, true);
    }

    void StartQueue(List<Track> tracks, int start, bool shuffleNow, bool allowAutoplay)
    {
        if (tracks == null || tracks.Count == 0) return;
        if (IsListenTogetherGuest() && !applyingRemoteListenTogether)
        {
            int pickIdx = Math.Max(0, Math.Min(start, tracks.Count - 1));
            GuestRequestTrack(tracks[pickIdx]);
            return;
        }
        if (tracks.Count == 1 && queue.Count > 0 && cur != null && !shuffleNow)
        {
            Track single = tracks[0];
            if (single != null)
            {
                int existingIdx = FindTrackInList(queue, single);
                if (existingIdx >= 0)
                {
                    PlayIndex(existingIdx);
                    if (allowAutoplay && autoplayQueueStart < 0 && autoPlayRadio &&
                        single.IsOnline && !string.IsNullOrEmpty(single.VideoId) && !IsListenTogetherGuest())
                    {
                        TryAutoplayRelated(single.VideoId, false);
                    }
                    return;
                }
                int curPosIdx = Math.Max(0, Math.Min(queue.Count - 1, qIndex));
                int insertAt = curPosIdx + 1;
                if (autoplayQueueStart >= 0 && insertAt > autoplayQueueStart)
                    insertAt = autoplayQueueStart;
                queue.Insert(insertAt, single);
                if (autoplayQueueStart >= 0 && insertAt <= autoplayQueueStart)
                    autoplayQueueStart++;
                while (queue.Count > 150)
                {
                    queue.RemoveAt(0);
                    insertAt = Math.Max(0, insertAt - 1);
                    if (autoplayQueueStart > 0) autoplayQueueStart--;
                }
                if (FindTrackInList(baseQueue, single) < 0)
                {
                    baseQueue.Add(single);
                    while (baseQueue.Count > 150) baseQueue.RemoveAt(0);
                }
                PlayIndex(insertAt);
                SyncHostQueueIfNeeded();
                if (allowAutoplay && autoPlayRadio && single.IsOnline &&
                    !string.IsNullOrEmpty(single.VideoId) && !IsListenTogetherGuest())
                {
                    TryAutoplayRelated(single.VideoId, false);
                }
                return;
            }
        }
        autoplayReqGen++;
        autoplayFetching = false;
        autoplayQueueStart = -1;
        autoplayChipsFetching = false;
        autoplayChips.Clear();
        autoplayChipIndex = 0;
        autoplaySeedVideoId = "";
        baseQueue = new List<Track>(tracks);
        queue = new List<Track>(tracks);
        qIndex = shuffleNow ? rnd.Next(queue.Count) : Math.Max(0, Math.Min(start, queue.Count - 1));
        if (shuffleNow && !shuffle) { shuffle = true; UpdateModeButtons(); }
        if (shuffle) ShuffleKeepCurrent();
        PlayIndex(qIndex);
        SyncHostQueueIfNeeded();
        if (allowAutoplay && autoPlayRadio && queue.Count <= 2 && cur != null && cur.IsOnline &&
            !string.IsNullOrEmpty(cur.VideoId) && !IsListenTogetherGuest())
        {
            TryAutoplayRelated(cur.VideoId, false);
        }
    }

    void ShuffleKeepCurrent()
    {
        if (queue.Count == 0) return;
        qIndex = Math.Max(0, Math.Min(queue.Count - 1, qIndex));
        Track c = queue[qIndex];
        List<Track> apTail = (autoplayQueueStart >= 0 && autoplayQueueStart < queue.Count)
            ? queue.GetRange(autoplayQueueStart, queue.Count - autoplayQueueStart)
            : null;
        List<Track> rest = new List<Track>(baseQueue);
        rest.Remove(c);
        for (int i = rest.Count - 1; i > 0; i--)
        {
            int j = rnd.Next(i + 1);
            Track tmp = rest[i]; rest[i] = rest[j]; rest[j] = tmp;
        }
        queue = new List<Track>();
        queue.Add(c);
        queue.AddRange(rest);
        int userCount = queue.Count;
        if (apTail != null && apTail.Count > 0)
        {
            queue.AddRange(apTail);
            autoplayQueueStart = userCount;
        }
        else
        {
            autoplayQueueStart = -1;
        }
        qIndex = 0;
    }

    void ToggleShuffle()
    {
        shuffle = !shuffle;
        if (queue.Count > 0 && cur != null)
        {
            if (shuffle)
            {
                qIndex = Math.Max(0, queue.IndexOf(cur));
                ShuffleKeepCurrent();
            }
            else
            {
                List<Track> apTail = (autoplayQueueStart >= 0 && autoplayQueueStart < queue.Count)
                    ? queue.GetRange(autoplayQueueStart, queue.Count - autoplayQueueStart)
                    : null;
                queue = new List<Track>(baseQueue);
                int userCount = queue.Count;
                if (apTail != null && apTail.Count > 0)
                {
                    queue.AddRange(apTail);
                    autoplayQueueStart = userCount;
                }
                else
                {
                    autoplayQueueStart = -1;
                }
                qIndex = Math.Max(0, queue.IndexOf(cur));
            }
        }
        UpdateModeButtons();
        SaveSettings();
        RefreshQueueSidebar();
        SyncHostQueueIfNeeded();
    }

    void PlayIndex(int i)
    {
        if (i < 0 || i >= queue.Count) return;
        if (IsListenTogetherGuest() && !applyingRemoteListenTogether)
        {
            if (cur == null || !Track.SameIdentity(queue[i], cur))
                GuestRequestTrack(queue[i]);
            return;
        }
        bool promotedFromAutoplay = false;
        if (!IsListenTogetherGuest() && autoplayQueueStart >= 0 && i >= autoplayQueueStart && autoplayQueueStart < queue.Count)
        {
            Track picked = queue[i];
            if (i != autoplayQueueStart)
            {
                queue.RemoveAt(i);
                queue.Insert(autoplayQueueStart, picked);
            }
            i = autoplayQueueStart;
            autoplayQueueStart++;
            if (autoplayQueueStart >= queue.Count) autoplayQueueStart = -1;
            if (FindTrackInList(baseQueue, picked) < 0) baseQueue.Add(picked);
            promotedFromAutoplay = true;
        }
        RecordListen();
        bool wasNoTrack = (cur == null);
        qIndex = i;
        cur = queue[i];
        if (!HasPendingSeekForCurrent())
            ClearPendingSeek();
        curStreamInfo = null;
        Interlocked.Increment(ref playGen);
        lastSeekCommitTick = 0;
        waitingForCache = false;
        awaitingStreamResolve = false;
        cacheAfterPlay = null;
        srcIsFile = true;
        sawPlaying = false;
        expectPlaying = true;
        loadStart = DateTime.Now;
        if (!EngOk) { AskInstallMpv(); return; }
        {
            if (cur.IsOnline) PlayOnline(cur);
            else StartSource(cur.Src, true);
        }
        double initPos = HasPendingSeekForCurrent() ? pendingSessionRestorePosSec : 0.0;
        playbackProgress = (cur.Dur > 0 && initPos > 0.0) ? Math.Max(0.0, Math.Min(1.0, initPos / cur.Dur)) : 0.0;
        timeCur = Util.Fmt((int)Math.Round(initPos));
        timeTot = Util.Fmt(cur.Dur);
        OnTrackChanged();
        if (promotedFromAutoplay)
        {
            SyncHostQueueIfNeeded();
            if (autoplayQueueStart < 0 && autoPlayRadio && !autoplayFetching &&
                cur != null && cur.IsOnline && !string.IsNullOrEmpty(cur.VideoId) && !IsListenTogetherGuest())
            {
                TryAutoplayRelated(cur.VideoId, false);
            }
        }
        if (wasNoTrack && !playerWanted && !playerAnimating && Visible && IsHandleCreated)
            AnimateMiniPlayerAppear();
        else if (bar != null && !bar.Visible && !playerWanted && !playerAnimating)
            LayoutAll();
    }

    void Advance(bool auto)
    {
        if (IsListenTogetherGuest())
        {
            if (auto) { StopAtEnd(); return; }
            if (!ListenTogetherService.EffectiveSongVotingEnabled)
            {
                if (!ListenTogetherService.SendGuestControlCommand("next", 0.0))
                    ShowGuestRateLimitToast("Wait a moment before changing songs");
                return;
            }
            BlockGuestSongChange();
            return;
        }
        if (queue.Count == 0) return;
        if (auto && repeat == 2) { PlayIndex(qIndex); return; }
        int n = qIndex + 1;
        if (n >= queue.Count)
        {
            if (repeat == 1 || !auto) n = 0;
            else if (auto && autoPlayRadio && !autoplayFetching && cur != null && cur.IsOnline &&
                     !string.IsNullOrEmpty(cur.VideoId) && !IsListenTogetherGuest())
            {
                TryAutoplayRelated(cur.VideoId, true);
                return;
            }
            else { StopAtEnd(); return; }
        }
        PlayIndex(n);
    }

    void ClearAutoplaySection(bool keepUpToCurrent)
    {
        if (autoplayQueueStart >= 0 && autoplayQueueStart < queue.Count)
        {
            int cutAt = keepUpToCurrent ? Math.Max(autoplayQueueStart, qIndex + 1) : autoplayQueueStart;
            if (cutAt < queue.Count)
            {
                List<Track> removed = new List<Track>();
                for (int i = cutAt; i < queue.Count; i++) removed.Add(queue[i]);
                queue.RemoveRange(cutAt, queue.Count - cutAt);
                for (int i = 0; i < removed.Count; i++)
                {
                    Track rt = removed[i];
                    if (rt != null && !queue.Contains(rt)) baseQueue.Remove(rt);
                }
            }
        }
        autoplayQueueStart = -1;
        autoplayChipsFetching = false;
        autoplayChips.Clear();
        autoplayChipIndex = 0;
        autoplaySeedVideoId = "";
    }

    bool PopulateAutoplayFromSiblings(Track picked, List<Track> candidates)
    {
        if (picked == null || candidates == null || candidates.Count == 0 || !autoPlayRadio || IsListenTogetherGuest())
            return false;

        List<Track> ordered = new List<Track>(candidates.Count);
        int pIdx = FindTrackInList(candidates, picked);
        if (pIdx >= 0)
        {
            for (int i = pIdx + 1; i < candidates.Count; i++) ordered.Add(candidates[i]);
            for (int i = 0; i < pIdx; i++) ordered.Add(candidates[i]);
        }
        else
        {
            ordered.AddRange(candidates);
        }

        autoplayReqGen++;
        autoplayFetching = false;
        autoplayChipsFetching = false;

        int cutAt = (autoplayQueueStart >= 0 && autoplayQueueStart <= queue.Count)
            ? Math.Max(autoplayQueueStart, qIndex + 1)
            : queue.Count;
        if (cutAt < queue.Count)
        {
            List<Track> removed = new List<Track>();
            for (int i = cutAt; i < queue.Count; i++) removed.Add(queue[i]);
            queue.RemoveRange(cutAt, queue.Count - cutAt);
            for (int i = 0; i < removed.Count; i++)
            {
                Track rt = removed[i];
                if (rt != null && !queue.Contains(rt)) baseQueue.Remove(rt);
            }
        }

        HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < queue.Count; i++)
        {
            Track qt = queue[i];
            if (qt != null && !string.IsNullOrEmpty(qt.Src))
                existing.Add(qt.Src);
        }

        int startNewIdx = queue.Count;
        int added = 0;
        for (int i = 0; i < ordered.Count; i++)
        {
            Track st = ordered[i];
            if (st == null || string.IsNullOrEmpty(st.Src)) continue;
            if (Track.SameIdentity(st, picked)) continue;
            if (existing.Contains(st.Src)) continue;
            if (!string.IsNullOrEmpty(st.VideoId) && dislikedTracks.Contains(st.VideoId)) continue;
            queue.Add(st);
            existing.Add(st.Src);
            added++;
        }

        if (added == 0)
        {
            if (autoplayQueueStart >= queue.Count) autoplayQueueStart = -1;
            return false;
        }

        autoplayQueueStart = startNewIdx;
        autoplaySeedVideoId = picked.IsOnline ? (picked.VideoId ?? "") : "";
        autoplayChips.Clear();
        autoplayChipIndex = 0;
        RefreshQueueSidebar();
        SyncHostQueueIfNeeded();
        SavePlaybackSession(false);
        EnsureAutoplayChipsLoaded();
        return true;
    }

    void StartPickedTrack(Track picked, List<Track> contextSiblings)
    {
        if (picked == null) return;
        if (IsListenTogetherGuest() && !applyingRemoteListenTogether)
        {
            GuestRequestTrack(picked);
            return;
        }
        StartQueue(new List<Track> { picked }, 0, false, false);
        if (!autoPlayRadio) return;
        if (!PopulateAutoplayFromSiblings(picked, contextSiblings))
        {
            if (picked.IsOnline && !string.IsNullOrEmpty(picked.VideoId) && !IsListenTogetherGuest())
                TryAutoplayRelated(picked.VideoId, false);
        }
    }

    void SetAutoplayEnabledFromUi(bool on)
    {
        autoPlayRadio = on;
        SaveSettings();
        if (!on)
        {
            autoplayReqGen++;
            autoplayFetching = false;
            ClearAutoplaySection(true);
            RefreshQueueSidebar();
            SyncHostQueueIfNeeded();
            SavePlaybackSession(false);
        }
        else
        {
            RefreshQueueSidebar();
            if (autoplayQueueStart < 0 && !autoplayFetching && cur != null && !IsListenTogetherGuest())
            {
                if (view == ViewKind.Album && albumTracks != null && albumTracks.Count > 1 &&
                    FindTrackInList(albumTracks, cur) >= 0 && PopulateAutoplayFromSiblings(cur, albumTracks))
                {
                }
                else if (view == ViewKind.Artist && artistTracks != null && artistTracks.Count > 1 &&
                    FindTrackInList(artistTracks, cur) >= 0 && PopulateAutoplayFromSiblings(cur, artistTracks))
                {
                }
                else if (cur.IsOnline && !string.IsNullOrEmpty(cur.VideoId))
                {
                    TryAutoplayRelated(cur.VideoId, false);
                }
            }
        }
        if (view == ViewKind.Settings && settingsSub == SettingsSub.PlayerAudio) RefreshSettings();
    }

    void EnsureAutoplayChipsLoaded()
    {
        if (simplifiedMode || !autoPlayRadio || autoplayQueueStart < 0 || autoplayFetching || autoplayChipsFetching || IsListenTogetherGuest())
            return;
        if (autoplayChips != null && autoplayChips.Count > 0)
            return;
        string seed = !string.IsNullOrEmpty(autoplaySeedVideoId)
            ? autoplaySeedVideoId
            : ((cur != null && cur.IsOnline) ? (cur.VideoId ?? "") : "");
        if (string.IsNullOrEmpty(seed))
            return;

        int myReqGen = autoplayReqGen;
        int reqGen = playGen;
        autoplayChipsFetching = true;
        MetrolistBrowse.FetchRadioQueueWithChips(seed, null, null, delegate(List<OnlineItem> items, List<RadioChip> chips)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated)
                {
                    autoplayChipsFetching = false;
                    return;
                }
                BeginInvoke(new Action(delegate
                {
                    autoplayChipsFetching = false;
                    if (IsDisposed || myReqGen != autoplayReqGen || playGen != reqGen) return;
                    if (!autoPlayRadio || autoplayQueueStart < 0) return;
                    if (autoplayChips != null && autoplayChips.Count > 0) return;
                    if (chips != null && chips.Count > 0)
                    {
                        autoplaySeedVideoId = seed;
                        autoplayChips = chips;
                        int selIdx = 0;
                        for (int ci = 0; ci < chips.Count; ci++)
                            if (chips[ci] != null && chips[ci].Selected) { selIdx = ci; break; }
                        autoplayChipIndex = selIdx;
                        RefreshQueueSidebar();
                        SavePlaybackSession(false);
                    }
                }));
            }
            catch
            {
                autoplayChipsFetching = false;
            }
        });
    }

    void RefreshAutoplayQueue()
    {
        if (!autoPlayRadio || IsListenTogetherGuest() || autoplayFetching) return;
        string seed = (cur != null && cur.IsOnline && !string.IsNullOrEmpty(cur.VideoId))
            ? cur.VideoId
            : autoplaySeedVideoId;
        if (string.IsNullOrEmpty(seed)) return;
        bool keepMood = autoplayChipIndex > 0 && autoplayChips != null &&
                        autoplayChipIndex < autoplayChips.Count &&
                        string.Equals(seed, autoplaySeedVideoId, StringComparison.OrdinalIgnoreCase);
        if (keepMood)
        {
            RadioChip ch = autoplayChips[autoplayChipIndex];
            TryAutoplayRelated(seed, ch != null ? ch.PlaylistId : null, ch != null ? ch.Params : null, false, true, true);
        }
        else
        {
            TryAutoplayRelated(seed, null, null, false, false, true);
        }
    }

    void TryAutoplayRelated(string seedVideoId, bool advanceAfter)
    {
        TryAutoplayRelated(seedVideoId, null, null, advanceAfter, false, false);
    }

    void TryAutoplayRelated(string seedVideoId, string playlistId, string chipParams, bool advanceAfter, bool preserveChips)
    {
        TryAutoplayRelated(seedVideoId, playlistId, chipParams, advanceAfter, preserveChips, false);
    }

    void TryAutoplayRelated(string seedVideoId, string playlistId, string chipParams, bool advanceAfter, bool preserveChips, bool preferFreshShuffle)
    {
        if (string.IsNullOrEmpty(seedVideoId))
        {
            if (advanceAfter) StopAtEnd();
            return;
        }
        int myReqGen = ++autoplayReqGen;
        autoplayFetching = true;
        int reqGen = playGen;
        if (queueSidebar != null)
        {
            queueSidebar.AutoplayLoading = true;
            if (queueSidebar.Visible) queueSidebar.Invalidate();
        }
        MetrolistBrowse.FetchRadioQueueWithChips(seedVideoId, playlistId, chipParams, delegate(List<OnlineItem> items, List<RadioChip> chips)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || myReqGen != autoplayReqGen || playGen != reqGen) return;
                    autoplayFetching = false;
                    if (!autoPlayRadio && !advanceAfter)
                    {
                        RefreshQueueSidebar();
                        return;
                    }
                    if (items == null || items.Count == 0)
                    {
                        if (autoplayQueueStart >= queue.Count) autoplayQueueStart = -1;
                        RefreshQueueSidebar();
                        if (advanceAfter) StopAtEnd();
                        return;
                    }
                    int cutAt = (autoplayQueueStart >= 0 && autoplayQueueStart <= queue.Count)
                        ? Math.Max(autoplayQueueStart, qIndex + 1)
                        : queue.Count;
                    HashSet<string> prevAutoplayIds = preferFreshShuffle
                        ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                        : null;
                    if (cutAt < queue.Count)
                    {
                        List<Track> removed = new List<Track>();
                        for (int i = cutAt; i < queue.Count; i++)
                        {
                            Track rm = queue[i];
                            removed.Add(rm);
                            if (prevAutoplayIds != null && rm != null && !string.IsNullOrEmpty(rm.VideoId))
                                prevAutoplayIds.Add(rm.VideoId);
                        }
                        queue.RemoveRange(cutAt, queue.Count - cutAt);
                        for (int i = 0; i < removed.Count; i++)
                        {
                            Track rt = removed[i];
                            if (rt != null && !queue.Contains(rt)) baseQueue.Remove(rt);
                        }
                    }
                    HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < queue.Count; i++)
                        if (queue[i] != null && !string.IsNullOrEmpty(queue[i].VideoId))
                            existing.Add(queue[i].VideoId);

                    List<OnlineItem> pickSource = items;
                    if (preferFreshShuffle && prevAutoplayIds != null)
                    {
                        List<OnlineItem> freshList = new List<OnlineItem>();
                        List<OnlineItem> repeatList = new List<OnlineItem>();
                        for (int i = 0; i < items.Count; i++)
                        {
                            OnlineItem it = items[i];
                            if (it == null || string.IsNullOrEmpty(it.Id)) continue;
                            if (existing.Contains(it.Id) || dislikedTracks.Contains(it.Id)) continue;
                            if (prevAutoplayIds.Contains(it.Id)) repeatList.Add(it);
                            else freshList.Add(it);
                        }
                        for (int i = freshList.Count - 1; i > 0; i--)
                        {
                            int j = rnd.Next(i + 1);
                            OnlineItem tmp = freshList[i]; freshList[i] = freshList[j]; freshList[j] = tmp;
                        }
                        for (int i = repeatList.Count - 1; i > 0; i--)
                        {
                            int j = rnd.Next(i + 1);
                            OnlineItem tmp = repeatList[i]; repeatList[i] = repeatList[j]; repeatList[j] = tmp;
                        }
                        pickSource = new List<OnlineItem>(freshList.Count + repeatList.Count);
                        pickSource.AddRange(freshList);
                        pickSource.AddRange(repeatList);
                    }

                    int startNewIdx = queue.Count;
                    int added = 0;
                    for (int i = 0; i < pickSource.Count && added < 15; i++)
                    {
                        OnlineItem it = pickSource[i];
                        if (it == null || string.IsNullOrEmpty(it.Id)) continue;
                        if (existing.Contains(it.Id) || dislikedTracks.Contains(it.Id)) continue;
                        Track t = GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId, it.Album, it.Year, it.Artists);
                        if (t == null) continue;
                        queue.Add(t);
                        existing.Add(it.Id);
                        added++;
                    }
                    if (added > 0)
                    {
                        autoplayQueueStart = startNewIdx;
                        autoplaySeedVideoId = seedVideoId;
                        if (!preserveChips && chips != null && chips.Count > 0)
                        {
                            autoplayChips = chips;
                            int selIdx = 0;
                            for (int ci = 0; ci < chips.Count; ci++)
                                if (chips[ci] != null && chips[ci].Selected) { selIdx = ci; break; }
                            autoplayChipIndex = selIdx;
                        }
                        RefreshQueueSidebar();
                        SyncHostQueueIfNeeded();
                        SavePlaybackSession(false);
                        if (advanceAfter)
                        {
                            if (undoSnackbar != null)
                                undoSnackbar.ShowNotice("Autoplay", "Added " + added + " related songs", null, 2600, null);
                            PlayIndex(startNewIdx);
                        }
                    }
                    else
                    {
                        if (autoplayQueueStart >= queue.Count) autoplayQueueStart = -1;
                        RefreshQueueSidebar();
                        if (advanceAfter) StopAtEnd();
                    }
                }));
            }
            catch
            {
                if (myReqGen == autoplayReqGen) autoplayFetching = false;
            }
        });
    }

    void Prev()
    {
        Prev(false);
    }

    void Prev(bool forcePrevTrack)
    {
        if (IsListenTogetherGuest())
        {
            double guestPos = 0;
            try { if (EngOk) guestPos = mpvEngine.Position; } catch { }
            if (!forcePrevTrack && guestPos > 3 && !ListenTogetherService.EffectiveSongVotingEnabled)
            {
                SeekTo(0);
                return;
            }
            if (!ListenTogetherService.EffectiveSongVotingEnabled)
            {
                if (!ListenTogetherService.SendGuestControlCommand("prev", 0.0))
                    ShowGuestRateLimitToast("Wait a moment before changing songs");
                return;
            }
            BlockGuestSongChange();
            return;
        }
        if (queue.Count == 0) return;
        double pos = 0;
        try { if (EngOk) pos = mpvEngine.Position; } catch { }
        if (!forcePrevTrack && pos > 3) { SeekTo(0); return; }
        int n = qIndex - 1;
        if (n < 0) n = repeat == 1 ? queue.Count - 1 : 0;
        PlayIndex(n);
    }

    void StopAtEnd()
    {
        RecordListen();
        lastSeekCommitTick = 0;
        expectPlaying = false;
        awaitingStreamResolve = false;
        try { if (EngOk) mpvEngine.Stop(); } catch { }
        playbackProgress = 0;
        timeCur = "0:00";
        UpdatePlayButton();
        RefreshPlayingFlag();
    }

    void TogglePlay()
    {
        if (cur == null)
        {
            if (BlockGuestSongChange()) return;
            if (list.Rows.Count > 0)
            {
                int first = -1;
                for (int i = 0; i < list.Rows.Count; i++) if (!list.Rows[i].IsHeader) { first = i; break; }
                if (first >= 0) OnActivated(first);
            }
            return;
        }
        if (!EngOk) { AskInstallMpv(); return; }
        try
        {
            if (expectPlaying)
            {
                expectPlaying = false;
                mpvEngine.Pause();
                SavePlaybackSession(false);
            }
            else
            {
                int st = mpvEngine.playState;
                if (st == 1 || st == 8 || st == 0) { PlayIndex(qIndex); return; }
                expectPlaying = true;
                mpvEngine.Play();
            }
        }
        catch { }
        UpdatePlayButton();
        RefreshPlayingFlag();
        double curPos = 0;
        try { if (EngOk) curPos = mpvEngine.Position; } catch { }
        EpisodeProgressService.UpdateProgress(cur, curPos, DurationNow(), true);
#if METROLIST_DEV
        DiagnosticsLogService.LogPlayback(expectPlaying ? "PLAY" : "PAUSE", (cur != null ? cur.Title : "") + " @ " + Util.Fmt((int)Math.Round(curPos)));
#endif
        SyncDiscordPresence();
        if (ListenTogetherService.IsConnected)
        {
            if (ListenTogetherService.IsHost)
                ListenTogetherService.BroadcastPlayback(expectPlaying ? "play" : "pause", cur, curPos, expectPlaying);
            else if (!applyingRemoteListenTogether && !ListenTogetherService.EffectiveSongVotingEnabled)
                ListenTogetherService.SendGuestControlCommand(expectPlaying ? "play" : "pause", curPos);
        }
    }

    int lastRealtimeSeekBroadcastTick = 0;
    double lastSeekCommitSec = 0;
    int lastSeekCommitTick = 0;
    DateTime suppressRemoteSeekUntilUtc = DateTime.MinValue;

    void HandleLiveSeekDrag(double frac)
    {
        if (cur == null || !EngOk) return;
        int dur = DurationNow();
        if (dur <= 0) return;
        if (IsListenTogetherGuest() && ListenTogetherService.EffectiveSongVotingEnabled) return;
        double targetSec = Math.Max(0.0, Math.Min(dur, frac * dur));
        timeCur = Util.Fmt((int)Math.Round(targetSec));
        playbackProgress = frac;
        if (!(playerView != null && playerView.Visible) && bar != null && bar.Visible)
            bar.Invalidate();
        if (ListenTogetherService.IsConnected)
            suppressRemoteSeekUntilUtc = DateTime.UtcNow.AddMilliseconds(450);
        if (!MpvPlayer.BitPerfectMode && srcIsFile && !awaitingStreamResolve && sawPlaying &&
            unchecked(Environment.TickCount - lastRealtimeSeekBroadcastTick) >= 250)
        {
            lastRealtimeSeekBroadcastTick = Environment.TickCount;
            try { mpvEngine.Position = targetSec; } catch { }
            if (ListenTogetherService.IsConnected)
            {
                if (ListenTogetherService.IsHost)
                    ListenTogetherService.BroadcastPlayback("seek", cur, targetSec, expectPlaying);
                else if (!ListenTogetherService.EffectiveSongVotingEnabled)
                    ListenTogetherService.SendGuestControlCommand("seek", targetSec);
            }
        }
    }

    void SeekTo(double sec)
    {
        if (!EngOk) return;
        if (IsListenTogetherGuest() && !applyingRemoteListenTogether && ListenTogetherService.EffectiveSongVotingEnabled) return;
        int dur = DurationNow();
        sec = Math.Max(0.0, sec);
        if (dur > 0 && sec > dur) sec = dur;
        if (dur > 0)
        {
            double frac = Math.Max(0.0, Math.Min(1.0, sec / dur));
            playbackProgress = frac;
            if (playerView != null)
            {
                playerView.Progress = frac;
                playerView.TimeCur = Util.Fmt((int)Math.Round(sec));
                playerView.Invalidate();
            }
            if (island != null && island.Visible)
            {
                island.SyncProgress(frac);
                island.TimeCur = Util.Fmt((int)Math.Round(sec));
                island.RequestRedraw();
            }
            timeCur = Util.Fmt((int)Math.Round(sec));
            bar.Invalidate();
        }
        lastSeekCommitSec = sec;
        lastSeekCommitTick = Environment.TickCount;
        bool engineLoaded = false;
        try
        {
            int st = mpvEngine.playState;
            engineLoaded = !awaitingStreamResolve && sawPlaying && (st == 2 || st == 3);
        }
        catch { }
        if (engineLoaded)
        {
            ClearPendingSeek();
            try { mpvEngine.Position = sec; } catch { }
        }
        else
        {
            SetPendingSeekForTrack(cur, sec);
        }
        EpisodeProgressService.UpdateProgress(cur, sec, dur, true);
#if METROLIST_DEV
        DiagnosticsLogService.LogPlayback("SEEK", (cur != null ? cur.Title : "") + " -> " + Util.Fmt((int)Math.Round(sec)));
#endif
        SyncDiscordPresence();
        if (!applyingRemoteListenTogether && ListenTogetherService.IsConnected)
            suppressRemoteSeekUntilUtc = DateTime.UtcNow.AddMilliseconds(450);
        if (ListenTogetherService.IsConnected)
        {
            if (ListenTogetherService.IsHost)
                ListenTogetherService.BroadcastPlayback("seek", cur, sec, expectPlaying);
            else if (!applyingRemoteListenTogether && !ListenTogetherService.EffectiveSongVotingEnabled)
                ListenTogetherService.SendGuestControlCommand("seek", sec);
        }
    }

    int DurationNow()
    {
        if (awaitingStreamResolve)
            return (cur != null && cur.Dur > 0) ? cur.Dur : 0;
        if (EngOk)
        {
            try
            {
                int st = mpvEngine.playState;
                int d = (int)Math.Round(mpvEngine.Duration);
                if (d > 0 && cur != null && st == 3 && sawPlaying && (cur.Dur <= 0 || Math.Abs(d - cur.Dur) >= 2))
                {
                    cur.Dur = d;
                    if (cur.IsOnline && !string.IsNullOrEmpty(cur.VideoId))
                        MetrolistBrowse.CacheDuration(cur.VideoId, d);
                    return d;
                }
                if (cur == null && d > 0) return d;
            }
            catch { }
        }
        if (cur != null && cur.Dur > 0) return cur.Dur;
        return 0;
    }

    volatile int physicalVolume = 80;
    volatile bool physicalMuted = false;
    int lastPhysicalVolPollTick = 0;

    const int BitPerfectSafeVolumeCap = 30;

    internal bool ConfirmBitPerfectVolumeSafety(string targetDevice, bool willLockVolume, out bool applySafeCap)
    {
        applySafeCap = false;
        int hwVol = -1;
        bool hwMute = false;
        bool hasHw = AudioEndpointVolume.TryGetVolume(targetDevice, out hwVol, out hwMute);
        int activeVol = willLockVolume ? (hasHw ? hwVol : -1) : volume;
        bool needsCap = activeVol > BitPerfectSafeVolumeCap;

        string msg;
        if (needsCap)
        {
            string kind = willLockVolume ? "Device volume" : "App volume";
            msg = string.Format(
                "WASAPI Exclusive bypasses the Windows mixer and DSP, which can cause a loud volume spike.\n\n{0} is {1}% — Metrolist will lower it to {2}% before switching.\n\nSome USB DACs ignore Windows volume in Exclusive mode. Check your amp/DAC knob too.",
                kind, activeVol, BitPerfectSafeVolumeCap);
        }
        else if (activeVol >= 0)
        {
            string kind = willLockVolume ? "Device volume" : "App volume";
            msg = string.Format(
                "WASAPI Exclusive bypasses the Windows mixer and DSP, which can cause a loud volume spike.\n\n{0} is {1}%. Double-check your headphones or amp/DAC volume before continuing.\n\nSome USB DACs ignore Windows volume in Exclusive mode.",
                kind, activeVol);
        }
        else
        {
            msg = "WASAPI Exclusive bypasses the Windows mixer and DSP, which can cause a loud volume spike.\n\nLower your headphones or amp/DAC volume before continuing.\n\nSome USB DACs ignore Windows volume in Exclusive mode.";
        }

        string confirmText = needsCap ? string.Format("Enable at {0}%", BitPerfectSafeVolumeCap) : "Enable";
        if (M3DialogForm.ShowAlert(this, "Volume spike warning", msg, confirmText, "Cancel", true) != DialogResult.OK)
            return false;

        applySafeCap = needsCap;
        return true;
    }

    internal void ApplyBitPerfectSafeVolumeCap(string targetDevice, bool lockVolume)
    {
        if (lockVolume)
        {
            if (!AudioEndpointVolume.TrySetVolume(targetDevice, BitPerfectSafeVolumeCap))
                AudioEndpointVolume.SetVolumeAsync(targetDevice, BitPerfectSafeVolumeCap, false);
            physicalVolume = BitPerfectSafeVolumeCap;
            lastPhysicalVolPollTick = Environment.TickCount;
        }
        else
        {
            volume = Math.Min(volume, BitPerfectSafeVolumeCap);
            if (EngOk)
            {
                try { mpvEngine.Volume = volume; } catch { }
            }
        }
    }

    internal bool SetBitPerfectModeWithSafety(bool enable, bool showSnackbar)
    {
        bool capApplied = false;
        if (enable && !MpvPlayer.BitPerfectMode)
        {
            if (!ConfirmBitPerfectVolumeSafety(MpvPlayer.AudioDevice, MpvPlayer.BitPerfectLockVolume, out capApplied))
                return false;
            if (capApplied)
                ApplyBitPerfectSafeVolumeCap(MpvPlayer.AudioDevice, MpvPlayer.BitPerfectLockVolume);
        }

        MpvPlayer.BitPerfectMode = enable;
        if (enable && equalizerSheet != null && equalizerSheet.Visible)
            equalizerSheet.CloseOverlay();
        if (mpvEngine != null) mpvEngine.ApplyAudioOutput();
        SyncPhysicalVolumeFromEndpoint(true);
        SyncPlayerViewState();
        FloatingVolumeBallForm.NotifyVolumeChanged();
        SaveSettings();

        if (showSnackbar && undoSnackbar != null)
        {
            string notice = enable
                ? (capApplied
                    ? string.Format("Bit-Perfect enabled (volume lowered to {0}%)", BitPerfectSafeVolumeCap)
                    : "Bit-Perfect mode enabled (WASAPI Exclusive)")
                : "Bit-Perfect mode disabled (Shared)";
            undoSnackbar.ShowMessage(notice, null, 2800);
        }
        if (playerView != null && playerView.Visible) playerView.Invalidate();
        return true;
    }

    internal bool SetBitPerfectLockVolumeWithSafety(bool lockVol)
    {
        bool capApplied = false;
        if (lockVol && MpvPlayer.BitPerfectMode && !MpvPlayer.BitPerfectLockVolume)
        {
            if (!ConfirmBitPerfectVolumeSafety(MpvPlayer.AudioDevice, true, out capApplied))
                return false;
            if (capApplied)
                ApplyBitPerfectSafeVolumeCap(MpvPlayer.AudioDevice, true);
        }

        MpvPlayer.BitPerfectLockVolume = lockVol;
        if (mpvEngine != null) mpvEngine.ApplyAudioOutput();
        SyncPhysicalVolumeFromEndpoint(true);
        SyncPlayerViewState();
        FloatingVolumeBallForm.NotifyVolumeChanged();
        SaveSettings();

        if (capApplied && undoSnackbar != null)
            undoSnackbar.ShowMessage(string.Format("100% volume lock enabled (device lowered to {0}%)", BitPerfectSafeVolumeCap), null, 2800);
        return true;
    }

    internal bool UsePhysicalEndpointVolume
    {
        get { return MpvPlayer.BitPerfectMode && MpvPlayer.BitPerfectLockVolume; }
    }

    internal void SyncPhysicalVolumeFromEndpoint(bool force)
    {
        if (!UsePhysicalEndpointVolume) return;
        int now = Environment.TickCount;
        if (!force)
        {
            if (AudioEndpointVolume.HasRecentWrite(600)) return;
            if (lastPhysicalVolPollTick != 0 && unchecked(now - lastPhysicalVolPollTick) < 750)
                return;
            lastPhysicalVolPollTick = now;
            AudioEndpointVolume.QueryVolumeAsync(MpvPlayer.AudioDevice, delegate(int pVol, bool pMute)
            {
                if (!AudioEndpointVolume.HasRecentWrite(600))
                {
                    physicalVolume = pVol;
                    physicalMuted = pMute;
                }
            });
            return;
        }
        lastPhysicalVolPollTick = now;
        int spVol;
        bool spMute;
        if (AudioEndpointVolume.TryGetVolume(MpvPlayer.AudioDevice, out spVol, out spMute))
        {
            physicalVolume = spVol;
            physicalMuted = spMute;
        }
    }

    void SetVolume(int v)
    {
        SetVolumeLive(v, true);
    }

    internal void SetVolumeLive(int v, bool persist)
    {
        int clamped = Math.Max(0, Math.Min(100, v));
        if (UsePhysicalEndpointVolume)
        {
            bool needUnmute = physicalMuted;
            bool needMpvUnmute = muted;
            physicalVolume = clamped;
            physicalMuted = false;
            muted = false;
            lastPhysicalVolPollTick = Environment.TickCount;
            AudioEndpointVolume.SetVolumeAsync(MpvPlayer.AudioDevice, clamped, needUnmute);
            if (needMpvUnmute && EngOk)
            {
                try { mpvEngine.Mute = false; } catch { }
            }
            if (playerView != null) playerView.VolumePct = clamped;
            if (island != null && !island.IsDisposed && island.Visible) SyncDynamicIsland();
            if (trayMenu != null && !trayMenu.IsDisposed && trayMenu.Visible) SyncTrayMenuState();
            FloatingVolumeBallForm.NotifyVolumeChanged();
            SyncWrappedSoundtrackVolume();
            return;
        }

        volume = clamped;
        muted = false;
        sleepFadeActive = false;
        if (EngOk)
        {
            try { mpvEngine.Volume = volume; mpvEngine.Mute = false; } catch { }
        }
        if (playerView != null) playerView.VolumePct = volume;
        if (island != null && !island.IsDisposed && island.Visible) SyncDynamicIsland();
        if (trayMenu != null && !trayMenu.IsDisposed && trayMenu.Visible) SyncTrayMenuState();
        FloatingVolumeBallForm.NotifyVolumeChanged();
        SyncWrappedSoundtrackVolume();
        if (persist) SaveSettings();
    }

    bool ApplyQueueMoveInMemory(int fromIdx, int toIdx, bool targetAboveAutoplay, bool clampEmptyAutoplay)
    {
        if (fromIdx < 0 || fromIdx >= queue.Count) return false;
        toIdx = Math.Max(0, Math.Min(queue.Count - 1, toIdx));

        bool hasAp = autoplayQueueStart >= 0 && autoplayQueueStart <= queue.Count;
        bool wasInAp = hasAp && fromIdx >= autoplayQueueStart;
        bool boundaryChanged = hasAp && ((wasInAp && targetAboveAutoplay) || (!wasInAp && !targetAboveAutoplay));
        if (toIdx == fromIdx && !boundaryChanged) return false;

        if (toIdx != fromIdx)
        {
            Track moving = queue[fromIdx];
            queue.RemoveAt(fromIdx);
            queue.Insert(toIdx, moving);
        }
        if (boundaryChanged)
        {
            if (wasInAp && targetAboveAutoplay) autoplayQueueStart++;
            else autoplayQueueStart = Math.Max(0, autoplayQueueStart - 1);
        }
        if (clampEmptyAutoplay && hasAp)
        {
            if (autoplayQueueStart >= queue.Count) autoplayQueueStart = -1;
            else if (autoplayQueueStart < 0) autoplayQueueStart = 0;
        }
        if (!shuffle)
        {
            int userCnt = (autoplayQueueStart >= 0 && autoplayQueueStart <= queue.Count) ? autoplayQueueStart : queue.Count;
            baseQueue = queue.GetRange(0, userCnt);
        }
        if (cur != null) qIndex = queue.IndexOf(cur);
        return true;
    }

    void MoveQueueTrackLive(int fromIdx, int toIdx, bool targetAboveAutoplay)
    {
        if ((IsListenTogetherGuest() && !applyingRemoteListenTogether) || queueLocked) return;
        ApplyQueueMoveInMemory(fromIdx, toIdx, targetAboveAutoplay, false);
    }

    void CommitQueueReorder(int origFromIdx, int finalIdx, bool targetAboveAutoplay)
    {
        if (IsListenTogetherGuest() && !applyingRemoteListenTogether)
        {
            if (!ListenTogetherService.EffectiveSongVotingEnabled &&
                origFromIdx >= 0 && finalIdx >= 0 && origFromIdx < queue.Count && finalIdx < queue.Count && origFromIdx != finalIdx)
            {
                if (IsRemoteQueueSyncing) ShowGuestRateLimitToast("Syncing host queue...");
                else if (!ListenTogetherService.SendGuestControlCommand("qmove", (origFromIdx * 10000 + finalIdx) / 1000.0))
                    ShowGuestRateLimitToast("Wait a moment before editing queue");
            }
            else
            {
                BlockGuestSongChange();
            }
            RefreshQueueSidebar();
            return;
        }
        if (autoplayQueueStart >= queue.Count) autoplayQueueStart = -1;
        else if (autoplayQueueStart < -1) autoplayQueueStart = -1;
        RefreshQueueSidebar();
        SyncHostQueueIfNeeded();
        SavePlaybackSession(false);
    }

    void ReorderQueue(int fromIdx, int toIdx, bool ignoreLock)
    {
        if (!ignoreLock && queueLocked) return;
        if (!ApplyQueueMoveInMemory(fromIdx, toIdx, true, true)) return;
        RefreshQueueSidebar();
        SyncHostQueueIfNeeded();
        SavePlaybackSession(false);
    }

    internal void ToggleMute()
    {
        if (UsePhysicalEndpointVolume)
        {
            bool nextMute = !physicalMuted;
            physicalMuted = nextMute;
            lastPhysicalVolPollTick = Environment.TickCount;
            AudioEndpointVolume.SetMuteAsync(MpvPlayer.AudioDevice, nextMute);
            if (island != null && !island.IsDisposed && island.Visible) SyncDynamicIsland();
            if (trayMenu != null && !trayMenu.IsDisposed && trayMenu.Visible) SyncTrayMenuState();
            FloatingVolumeBallForm.NotifyVolumeChanged();
            SyncWrappedSoundtrackVolume();
            return;
        }
        muted = !muted;
        try { if (EngOk) mpvEngine.Mute = muted; } catch { }
        if (island != null && !island.IsDisposed && island.Visible) SyncDynamicIsland();
        if (trayMenu != null && !trayMenu.IsDisposed && trayMenu.Visible) SyncTrayMenuState();
        FloatingVolumeBallForm.NotifyVolumeChanged();
        SyncWrappedSoundtrackVolume();
    }

    void EnqueueInit(Track t)
    {
        if (queue.Count == 0)
        {
            baseQueue = new List<Track>(new Track[] { t });
            queue = new List<Track>(new Track[] { t });
            PlayIndex(0);
            SyncHostQueueIfNeeded();
        }
    }

    void Enqueue(Track t)
    {
        if (IsListenTogetherGuest() && !applyingRemoteListenTogether)
        {
            if (!ListenTogetherService.EffectiveSongVotingEnabled && t != null && t.IsOnline && !string.IsNullOrEmpty(t.VideoId))
            {
                if (IsRemoteQueueSyncing) { ShowGuestRateLimitToast("Syncing host queue..."); return; }
                if (!ListenTogetherService.SendGuestQueueCommand("qadd", t))
                {
                    ShowGuestRateLimitToast("Wait a moment before editing queue");
                    return;
                }
                if (undoSnackbar != null)
                    undoSnackbar.ShowTrackNotification("Added to room queue", t, null, 2800, null);
            }
            else
            {
                GuestRequestTrack(t);
            }
            return;
        }
        if (queue.Count == 0) { EnqueueInit(t); return; }
        if (autoplayQueueStart >= 0 && autoplayQueueStart <= queue.Count)
        {
            queue.Insert(autoplayQueueStart, t);
            autoplayQueueStart++;
        }
        else
        {
            queue.Add(t);
        }
        baseQueue.Add(t);
        RefreshQueueSidebar();
        SyncHostQueueIfNeeded();
        SavePlaybackSession(false);
    }

    void PlayNext(Track t)
    {
        if (IsListenTogetherGuest() && !applyingRemoteListenTogether)
        {
            if (!ListenTogetherService.EffectiveSongVotingEnabled && t != null && t.IsOnline && !string.IsNullOrEmpty(t.VideoId))
            {
                if (IsRemoteQueueSyncing) { ShowGuestRateLimitToast("Syncing host queue..."); return; }
                if (!ListenTogetherService.SendGuestQueueCommand("qnext", t))
                {
                    ShowGuestRateLimitToast("Wait a moment before editing queue");
                    return;
                }
                if (undoSnackbar != null)
                    undoSnackbar.ShowTrackNotification("Queued next for the room", t, null, 2800, null);
            }
            else
            {
                GuestRequestTrack(t);
            }
            return;
        }
        if (queue.Count == 0) { EnqueueInit(t); return; }
        int insAt = qIndex + 1;
        queue.Insert(insAt, t);
        if (autoplayQueueStart >= 0 && insAt <= autoplayQueueStart)
            autoplayQueueStart++;
        int bi = cur != null ? baseQueue.IndexOf(cur) : baseQueue.Count - 1;
        baseQueue.Insert(Math.Max(0, bi) + 1, t);
        RefreshQueueSidebar();
        SyncHostQueueIfNeeded();
        SavePlaybackSession(false);
    }

    void RemoveFromQueue(int i)
    {
        if (IsListenTogetherGuest() && !applyingRemoteListenTogether)
        {
            if (!ListenTogetherService.EffectiveSongVotingEnabled &&
                i >= 0 && i < queue.Count && queue[i] != null && !string.IsNullOrEmpty(queue[i].VideoId))
            {
                if (IsRemoteQueueSyncing) { ShowGuestRateLimitToast("Syncing host queue..."); return; }
                if (!ListenTogetherService.SendGuestQueueCommand("qrem", queue[i]))
                    ShowGuestRateLimitToast("Wait a moment before editing queue");
            }
            else
            {
                BlockGuestSongChange();
            }
            return;
        }
        if (i < 0 || i >= queue.Count) return;
        Track t = queue[i];
        queue.RemoveAt(i);
        baseQueue.Remove(t);
        if (autoplayQueueStart >= 0)
        {
            if (i < autoplayQueueStart) autoplayQueueStart--;
            if (autoplayQueueStart >= queue.Count) autoplayQueueStart = -1;
        }
        if (i < qIndex) qIndex--;
        else if (i == qIndex)
        {
            if (queue.Count == 0) { qIndex = -1; StopAtEnd(); }
            else { qIndex = Math.Min(qIndex, queue.Count - 1); PlayIndex(qIndex); }
        }
        RefreshList(true);
        SyncHostQueueIfNeeded();
        SavePlaybackSession(false);
    }

    void HandleEnded()
    {
        sawPlaying = false;
        if (sleepStopAtTrackEnd)
        {
            sleepStopAtTrackEnd = false;
            UpdateSleepTimerLabel();
            StopAtEnd();
            return;
        }
        Advance(true);
    }

    void HandleFailed()
    {
        if (IsListenTogetherGuest())
        {
            failCount = 0;
            expectPlaying = false;
            UpdatePlayButton();
            RefreshPlayingFlag();
            ListenTogetherService.RequestHostStateResync();
            return;
        }
        failCount++;
        if (failCount >= Math.Min(Math.Max(1, queue.Count), 5)) { failCount = 0; StopAtEnd(); }
        else Advance(true);
    }
}
