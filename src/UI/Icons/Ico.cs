using System;
using System.Drawing;
using System.Drawing.Drawing2D;

enum IK
{
    None, Play, Pause, Next, Prev, Shuffle, Repeat, RepeatOne,
    Heart, HeartFill, Volume, Mute, Search, Note, Disc, Person,
    List, Queue, Folder, Timer, Down, Lyrics, Add, More, Globe,
    Download, DownloadDone, Back, Menu, Sparkle, Close,
    Home, ChevronLeft, ChevronRight, Check, Gear,
    Explore, Stats, History, Equalizer, Speed, Translate,
    Radio, Library, Share, Bedtime,
    ArrowRight, ArrowTopLeft, TrendingUp, Cached, ListenTogether, Lock, LockOpen, Account
}

static class Ico
{
    static string DrawableName(IK k, bool filled)
    {
        switch (k)
        {
            case IK.Play: return "play";
            case IK.Pause: return "pause";
            case IK.Next: return "skip_next";
            case IK.Prev: return "skip_previous";
            case IK.Shuffle: return "shuffle";
            case IK.Repeat: return "repeat";
            case IK.RepeatOne: return "repeat_one";
            case IK.Heart: return filled ? "favorite" : "favorite_border";
            case IK.HeartFill: return "favorite";
            case IK.Volume: return "volume_up";
            case IK.Mute: return "volume_off";
            case IK.Search: return "search";
            case IK.Note: return "music_note";
            case IK.Disc: return "album";
            case IK.Person: return "artist";
            case IK.List: return "playlist_play";
            case IK.Queue: return "queue_music";
            case IK.Folder: return "storage";
            case IK.Timer: return "timer";
            case IK.Down: return "expand_more";
            case IK.Lyrics: return "lyrics";
            case IK.Add: return "add";
            case IK.More: return "more_vert";
            case IK.Globe: return "language";
            case IK.Download: return "download";
            case IK.DownloadDone: return "offline";
            case IK.Back: return "arrow_back";
            case IK.Menu: return "list";
            case IK.Sparkle: return "tune";
            case IK.Close: return "close";
            case IK.Home: return filled ? "home_filled" : "home_outlined";
            case IK.ChevronLeft: return "navigate_before";
            case IK.ChevronRight: return "navigate_next";
            case IK.Check: return "check";
            case IK.Gear: return "settings";
            case IK.Explore: return "explore_outlined";
            case IK.Stats: return "stats";
            case IK.History: return "history";
            case IK.Equalizer: return "equalizer";
            case IK.Speed: return "speed";
            case IK.Translate: return "translate";
            case IK.Radio: return "radio";
            case IK.Library: return filled ? "library_music_filled" : "library_music_outlined";
            case IK.Share: return "share";
            case IK.Bedtime: return "bedtime";
            case IK.ArrowRight: return "arrow_forward";
            case IK.ArrowTopLeft: return "arrow_top_left";
            case IK.TrendingUp: return "trending_up";
            case IK.Cached: return "cached";
            case IK.ListenTogether: return filled ? "group_filled" : "group_outlined";
            case IK.Lock: return "lock";
            case IK.LockOpen: return "lock_open";
            case IK.Account: return "account";
            default: return null;
        }
    }

    public static void Draw(Graphics g, IK k, RectangleF r, Color col, bool filled = false)
    {
        if (k == IK.None) return;
        string name = DrawableName(k, filled);
        if (name != null && RadixIcons.Draw(g, name, r, col))
            return;
    }
}
