using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class LyricLine
{
    public double T;
    public string Text;
    public string Rom;      // romanization (filled in later, may stay null)
    public string Trans;    // translated lyric line (filled in when Lyrics Translation is enabled)
}

class LyricsResult
{
    public List<LyricLine> Lines = new List<LyricLine>();
    public bool Synced;
    public string Status = "";
}
