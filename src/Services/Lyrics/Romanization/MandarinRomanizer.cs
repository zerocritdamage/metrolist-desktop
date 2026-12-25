using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// ===============================================================
//  Mandarin Chinese -> Pinyin romanizer, fully offline.
//  1:1 port of upstream Metrolist MandarinRomanizer.jvm.kt
//  Reads data\mandarin.bin (MPY1 format) containing 42,985 phrases
//  and 65,536 character pronunciations.
// ===============================================================
static class MandarinRomanizer
{
    static readonly string[] characters = new string[65536];
    static readonly Dictionary<string, string> phrases = new Dictionary<string, string>();
    static int maxPhraseLength = 1;
    static bool loaded = false;
    static readonly object lk = new object();

    public static string DictPath = null;

    public static bool Available
    {
        get
        {
            EnsureLoaded();
            return phrases.Count > 0;
        }
    }

    sealed class PinyinBits
    {
        readonly Stream s;
        int val = 0;
        int len = 0;

        public PinyinBits(Stream st)
        {
            s = st;
        }

        public int Read(int w)
        {
            while (len < w)
            {
                int b = s.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                val = (val << 8) | b;
                len += 8;
            }
            len -= w;
            int r = (int)((uint)val >> len);
            val = val & ((1 << len) - 1);
            return r;
        }
    }

    static void EnsureLoaded()
    {
        lock (lk)
        {
            if (loaded) return;
            loaded = true;
            try
            {
                string path = DictPath;
                if (string.IsNullOrEmpty(path))
                {
                    string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                    string[] candidates = new string[]
                    {
                        Path.Combine(Path.Combine(AppWindow.AppDir(), "data"), "mandarin.bin"),
                        Path.Combine(Path.Combine(AppWindow.SharedRuntimeDir(), "data"), "mandarin.bin"),
                        Path.GetFullPath(Path.Combine(exeDir, "..\\data\\mandarin.bin")),
                        Path.Combine(Path.Combine(exeDir, "data"), "mandarin.bin"),
                        Path.Combine(exeDir, "mandarin.bin")
                    };
                    for (int c = 0; c < candidates.Length; c++)
                    {
                        if (File.Exists(candidates[c])) { path = candidates[c]; break; }
                    }
                }
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] b4 = new byte[4];
                    if (fs.Read(b4, 0, 4) < 4) return;
                    int magic = (b4[0] << 24) | (b4[1] << 16) | (b4[2] << 8) | b4[3];
                    if (magic != 0x4d505931) return; // 'M' 'P' 'Y' '1'

                    Func<int> readUShort = delegate
                    {
                        int b0 = fs.ReadByte(); int b1 = fs.ReadByte();
                        return (b0 << 8) | b1;
                    };
                    Func<int> readInt = delegate
                    {
                        int b0 = fs.ReadByte(); int b1 = fs.ReadByte(); int b2 = fs.ReadByte(); int b3 = fs.ReadByte();
                        return (b0 << 24) | (b1 << 16) | (b2 << 8) | b3;
                    };
                    Func<string> readUTF = delegate
                    {
                        int ulen = readUShort();
                        byte[] ubuf = new byte[ulen];
                        int readTotal = 0;
                        while (readTotal < ulen)
                        {
                            int r = fs.Read(ubuf, readTotal, ulen - readTotal);
                            if (r <= 0) break;
                            readTotal += r;
                        }
                        return Encoding.UTF8.GetString(ubuf, 0, readTotal);
                    };

                    int sylCount = readUShort();
                    string[] syllables = new string[sylCount];
                    for (int i = 0; i < sylCount; i++) syllables[i] = readUTF();

                    int alphaCount = readUShort();
                    char[] alphabet = new char[alphaCount];
                    for (int i = 0; i < alphaCount; i++) alphabet[i] = (char)readUShort();

                    int sylWidth = fs.ReadByte();
                    int charWidth = fs.ReadByte();
                    int runs = readUShort();
                    int phraseCount = readInt();

                    PinyinBits bits = new PinyinBits(fs);
                    for (int i = 0; i < runs; i++)
                    {
                        int start = bits.Read(16);
                        int count = bits.Read(16);
                        for (int off = 0; off < count; off++)
                        {
                            characters[start + off] = syllables[bits.Read(sylWidth)];
                        }
                    }

                    string prev = "";
                    int maxLen = 1;
                    for (int i = 0; i < phraseCount; i++)
                    {
                        int pfx = bits.Read(4);
                        int sfx = bits.Read(4);
                        char[] sfxChars = new char[sfx];
                        for (int c = 0; c < sfx; c++) sfxChars[c] = alphabet[bits.Read(charWidth)];
                        string phrase = (pfx <= prev.Length ? prev.Substring(0, pfx) : prev) + new string(sfxChars);
                        if (phrase.Length > maxLen) maxLen = phrase.Length;

                        StringBuilder psb = new StringBuilder();
                        for (int c = 0; c < phrase.Length; c++)
                        {
                            if (c > 0) psb.Append(' ');
                            int bit = bits.Read(1);
                            if (bit == 1) psb.Append(syllables[bits.Read(sylWidth)]);
                            else psb.Append(characters[(int)phrase[c]] ?? phrase[c].ToString());
                        }
                        phrases[phrase] = psb.ToString();
                        prev = phrase;
                    }
                    maxPhraseLength = maxLen;
                }
            }
            catch { }
        }
    }

    static bool IsPinyinWordChar(char c)
    {
        return char.IsLetterOrDigit(c) || c == '\'';
    }

    public static string Convert(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        EnsureLoaded();
        if (phrases.Count == 0) return null;

        List<string> tokens = new List<string>();
        int index = 0;
        int n = text.Length;

        while (index < n)
        {
            char ch = text[index];
            if (ch <= ' ')
            {
                index++;
                continue;
            }

            int end = index + 1;
            if (ch >= 0x4e00 && ch <= 0x9fa5)
            {
                string phrase = null;
                int maxLookup = Math.Min(maxPhraseLength, n - index);
                for (int len = maxLookup; len >= 2; len--)
                {
                    string sub = text.Substring(index, len);
                    string match;
                    if (phrases.TryGetValue(sub, out match))
                    {
                        phrase = match;
                        end = index + len;
                        break;
                    }
                }
                if (phrase != null)
                {
                    tokens.Add(phrase);
                }
                else
                {
                    string single = characters[(int)ch];
                    tokens.Add(single ?? ch.ToString());
                }
            }
            else
            {
                if (IsPinyinWordChar(ch))
                {
                    while (end < n && !(text[end] >= 0x4e00 && text[end] <= 0x9fa5) && IsPinyinWordChar(text[end]))
                        end++;
                }
                string token = text.Substring(index, end - index);
                bool anyNonAscii = false;
                for (int k = 0; k < token.Length; k++)
                {
                    if (token[k] > 127) { anyNonAscii = true; break; }
                }

                if (anyNonAscii)
                {
                    StringBuilder tsb = new StringBuilder();
                    for (int k = 0; k < token.Length; k++)
                    {
                        char tc = token[k];
                        string tcRom = characters[(int)tc];
                        if (tsb.Length > 0) tsb.Append(' ');
                        tsb.Append(tcRom ?? tc.ToString());
                    }
                    tokens.Add(tsb.ToString());
                }
                else
                {
                    tokens.Add(token);
                }
            }
            index = end;
        }

        StringBuilder res = new StringBuilder();
        for (int i = 0; i < tokens.Count; i++)
        {
            if (res.Length > 0) res.Append(' ');
            res.Append(tokens[i]);
        }

        string raw = res.ToString();
        raw = Regex.Replace(raw, @" {2,}", " ");
        raw = Regex.Replace(raw, @"\s+([，。！？,.!?;:])", "$1");
        raw = Regex.Replace(raw, @"([，。！？,.!?;:])\s+", "$1");
        return StripAccents(raw).Trim();
    }

    public static string StripAccents(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        StringBuilder sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case 'à': case 'á': case 'â': case 'ã': case 'ä': case 'å': case 'ā': case 'ă': case 'ą': case 'ǎ':
                    sb.Append('a'); break;
                case 'À': case 'Á': case 'Â': case 'Ã': case 'Ä': case 'Å': case 'Ā': case 'Ă': case 'Ą': case 'Ǎ':
                    sb.Append('A'); break;
                case 'è': case 'é': case 'ê': case 'ë': case 'ē': case 'ĕ': case 'ė': case 'ę': case 'ě':
                    sb.Append('e'); break;
                case 'È': case 'É': case 'Ê': case 'Ë': case 'Ē': case 'Ĕ': case 'Ė': case 'Ę': case 'Ě':
                    sb.Append('E'); break;
                case 'ì': case 'í': case 'î': case 'ï': case 'ĩ': case 'ī': case 'ĭ': case 'į': case 'ı': case 'ǐ':
                    sb.Append('i'); break;
                case 'Ì': case 'Í': case 'Î': case 'Ï': case 'Ĩ': case 'Ī': case 'Ĭ': case 'Į': case 'İ': case 'Ǐ':
                    sb.Append('I'); break;
                case 'ò': case 'ó': case 'ô': case 'õ': case 'ö': case 'ø': case 'ō': case 'ŏ': case 'ő': case 'ǒ':
                    sb.Append('o'); break;
                case 'Ò': case 'Ó': case 'Ô': case 'Õ': case 'Ö': case 'Ø': case 'Ō': case 'Ŏ': case 'Ő': case 'Ǒ':
                    sb.Append('O'); break;
                case 'ù': case 'ú': case 'û': case 'ü': case 'ũ': case 'ū': case 'ŭ': case 'ů': case 'ű': case 'ų': case 'ǔ': case 'ǘ': case 'ǚ': case 'ǜ':
                    sb.Append('u'); break;
                case 'Ù': case 'Ú': case 'Û': case 'Ü': case 'Ũ': case 'Ū': case 'Ŭ': case 'Ů': case 'Ű': case 'Ų': case 'Ǔ': case 'Ǚ': case 'Ǜ':
                    sb.Append('U'); break;
                default:
                    sb.Append(c); break;
            }
        }
        return sb.ToString();
    }
}
