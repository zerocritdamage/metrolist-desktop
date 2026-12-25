using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class LyricWord
{
    public string Text = "";
    public string Rom = "";
    public double StartT;
    public double EndT;
}

class LyricLine
{
    public double T;
    public double EndT;
    public string Text;
    public string Rom;              // romanization (filled in later, may stay null)
    public bool RomFromProvider;    // true when Rom came from TTML transliteration / x-roman
    public string Trans;            // translated lyric line (filled in when Lyrics Translation is enabled)
    public string BackgroundText;   // background vocal line ({bg} or x-bg span)
    public string Agent;            // singer agent id (e.g. "v1", "v2", "v1000")
    public bool IsBackground;
    public List<LyricWord> Words;   // word-by-word sync timestamps when available

    public bool HasWordRom()
    {
        if (Words == null) return false;
        for (int i = 0; i < Words.Count; i++)
            if (!string.IsNullOrEmpty(Words[i].Rom)) return true;
        return false;
    }
}

class LyricsResult
{
    public List<LyricLine> Lines = new List<LyricLine>();
    public bool Synced;
    public string Status = "";
    public string Provider = "";
    public string RawText = "";
}

class LyricsCandidate
{
    public string Provider = "";
    public string Title = "";
    public string Artist = "";
    public string Album = "";
    public string RawLrc = "";
    public string RawPlain = "";
    public string Preview = "";
    public int DurationSec;
    public bool Synced;
    public bool WordSynced;
    public bool HasProviderRom;
    public double MatchScore;
}
