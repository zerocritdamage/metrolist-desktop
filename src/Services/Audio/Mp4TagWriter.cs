using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;

// Pure-C# lossless MP4/M4A metadata & cover-art (moov/udta/meta/ilst) writer.
// Supports both YouTube fMP4 (empty stco + relative moof/sidx) and standard MP4 (adjusts stco/co64).
static class Mp4TagWriter
{
    public static byte[] FetchCoverJpeg(Track t)
    {
        if (t == null) return null;
        List<string> urls = new List<string>();
        string reg = ArtLoader.GetTrackArtUrl(t.Src);
        if (!string.IsNullOrEmpty(reg)) urls.Add(reg);
        if (t.IsOnline && !string.IsNullOrEmpty(t.VideoId))
            urls.Add("https://i.ytimg.com/vi/" + t.VideoId + "/hqdefault.jpg");
        for (int i = 0; i < urls.Count; i++)
        {
            byte[] raw = DownloadBytes(urls[i]);
            if (raw == null || raw.Length < 256) continue;
            byte[] squareJpg = NormalizeSquareJpeg(raw, 600);
            if (squareJpg != null && squareJpg.Length > 256) return squareJpg;
        }
        return null;
    }

    static byte[] DownloadBytes(string url)
    {
        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                if (s == null) return null;
                byte[] buf = new byte[16384];
                int n;
                int total = 0;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    total += n;
                    if (total > 8 * 1024 * 1024) return null;
                    ms.Write(buf, 0, n);
                }
                return ms.ToArray();
            }
        }
        catch
        {
            return null;
        }
    }

    static byte[] NormalizeSquareJpeg(byte[] raw, int maxSide)
    {
        try
        {
            using (MemoryStream inMs = new MemoryStream(raw))
            using (Image src = Image.FromStream(inMs))
            {
                if (src.Width <= 16 || src.Height <= 16) return null;
                int side = Math.Min(src.Width, src.Height);
                int outSide = Math.Min(maxSide, side);
                int sx = (src.Width - side) / 2;
                int sy = (src.Height - side) / 2;
                using (Bitmap bmp = new Bitmap(outSide, outSide, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(src, new Rectangle(0, 0, outSide, outSide), new Rectangle(sx, sy, side, side), GraphicsUnit.Pixel);
                    }
                    using (MemoryStream outMs = new MemoryStream())
                    {
                        ImageCodecInfo jpgCodec = GetJpegCodec();
                        if (jpgCodec != null)
                        {
                            using (EncoderParameters ep = new EncoderParameters(1))
                            {
                                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                                bmp.Save(outMs, jpgCodec, ep);
                            }
                        }
                        else
                        {
                            bmp.Save(outMs, ImageFormat.Jpeg);
                        }
                        return outMs.ToArray();
                    }
                }
            }
        }
        catch
        {
            return null;
        }
    }

    static ImageCodecInfo GetJpegCodec()
    {
        ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
        for (int i = 0; i < codecs.Length; i++)
            if (codecs[i].FormatID == ImageFormat.Jpeg.Guid) return codecs[i];
        return null;
    }

    public static bool EmbedTags(string m4aPath, string title, string artist, string album, int year, byte[] coverJpeg)
    {
        if (string.IsNullOrEmpty(m4aPath) || !File.Exists(m4aPath)) return false;
        string tmpPath = m4aPath + ".tag.tmp";
        try
        {
            long moovPos = -1, moovSize = 0, mdatPos = -1;
            long fileLen;
            using (FileStream fs = File.OpenRead(m4aPath))
            {
                fileLen = fs.Length;
                long pos = 0;
                byte[] hdr = new byte[8];
                byte[] ext = new byte[8];
                while (pos + 8 <= fileLen)
                {
                    fs.Position = pos;
                    if (!ReadFull(fs, hdr, 8)) break;
                    uint sz32 = ReadU32BE(hdr, 0);
                    string typ = Encoding.ASCII.GetString(hdr, 4, 4);
                    long boxSize;
                    int hdrLen = 8;
                    if (sz32 == 1)
                    {
                        if (!ReadFull(fs, ext, 8)) break;
                        boxSize = ReadI64BE(ext, 0);
                        hdrLen = 16;
                    }
                    else if (sz32 == 0)
                    {
                        boxSize = fileLen - pos;
                    }
                    else
                    {
                        boxSize = sz32;
                    }
                    if (boxSize < hdrLen || pos + boxSize > fileLen) break;
                    if (typ == "moov" && moovPos < 0)
                    {
                        if (hdrLen != 8 || boxSize > 32 * 1024 * 1024) return false;
                        moovPos = pos;
                        moovSize = boxSize;
                    }
                    else if (typ == "mdat" && mdatPos < 0)
                    {
                        mdatPos = pos;
                    }
                    pos += boxSize;
                }
            }

            if (moovPos < 0 || moovSize < 8) return false;

            byte[] oldMoov = new byte[(int)moovSize];
            using (FileStream fs = File.OpenRead(m4aPath))
            {
                fs.Position = moovPos;
                if (!ReadFull(fs, oldMoov, oldMoov.Length)) return false;
            }

            byte[] udtaBox = BuildUdtaBox(title, artist, album, year, coverJpeg);
            if (udtaBox == null || udtaBox.Length == 0) return false;

            byte[] newMoov = RebuildMoovWithUdta(oldMoov, udtaBox);
            if (newMoov == null) return false;

            long delta = newMoov.Length - oldMoov.Length;
            if (delta != 0 && (mdatPos < 0 || moovPos < mdatPos))
                ShiftChunkOffsetsInMoov(newMoov, 8, newMoov.Length, delta);

            using (FileStream src = File.OpenRead(m4aPath))
            using (FileStream dst = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                CopyRange(src, dst, 0, moovPos);
                dst.Write(newMoov, 0, newMoov.Length);
                long tailPos = moovPos + moovSize;
                CopyRange(src, dst, tailPos, fileLen - tailPos);
            }

            FileInfo fi = new FileInfo(tmpPath);
            if (!fi.Exists || fi.Length <= 0)
            {
                try { File.Delete(tmpPath); } catch { }
                return false;
            }

            try
            {
                File.Copy(tmpPath, m4aPath, true);
                File.Delete(tmpPath);
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                return false;
            }
            return true;
        }
        catch
        {
            try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            return false;
        }
    }

    static byte[] BuildUdtaBox(string title, string artist, string album, int year, byte[] coverJpeg)
    {
        List<byte[]> items = new List<byte[]>();
        if (!string.IsNullOrEmpty(title)) items.Add(BuildTextItem(new byte[] { 0xA9, (byte)'n', (byte)'a', (byte)'m' }, title));
        if (!string.IsNullOrEmpty(artist)) items.Add(BuildTextItem(new byte[] { 0xA9, (byte)'A', (byte)'R', (byte)'T' }, artist));
        if (!string.IsNullOrEmpty(album)) items.Add(BuildTextItem(new byte[] { 0xA9, (byte)'a', (byte)'l', (byte)'b' }, album));
        if (year > 0) items.Add(BuildTextItem(new byte[] { 0xA9, (byte)'d', (byte)'a', (byte)'y' }, year.ToString()));
        if (coverJpeg != null && coverJpeg.Length > 0) items.Add(BuildCoverItem(coverJpeg));
        if (items.Count == 0) return null;

        byte[] ilst = WrapBox("ilst", Concat(items));
        byte[] hdlrPayload = new byte[]
        {
            0, 0, 0, 0,             // version + flags
            0, 0, 0, 0,             // pre_defined
            (byte)'m', (byte)'d', (byte)'i', (byte)'r', // handler_type
            (byte)'a', (byte)'p', (byte)'p', (byte)'l', // manufacturer
            0, 0, 0, 0,             // reserved
            0, 0, 0, 0,             // reserved
            0                       // name terminator
        };
        byte[] hdlr = WrapBox("hdlr", hdlrPayload);
        byte[] metaBody = Concat(new List<byte[]> { new byte[] { 0, 0, 0, 0 }, hdlr, ilst });
        byte[] meta = WrapBox("meta", metaBody);
        return WrapBox("udta", meta);
    }

    static byte[] BuildTextItem(byte[] atom4, string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        byte[] dataPayload = new byte[8 + utf8.Length];
        WriteU32BE(dataPayload, 0, 1); // typeIndicator = 1 (UTF-8)
        WriteU32BE(dataPayload, 4, 0); // locale = 0
        Array.Copy(utf8, 0, dataPayload, 8, utf8.Length);
        byte[] dataBox = WrapBox("data", dataPayload);
        return WrapBox(atom4, dataBox);
    }

    static byte[] BuildCoverItem(byte[] jpegBytes)
    {
        byte[] dataPayload = new byte[8 + jpegBytes.Length];
        WriteU32BE(dataPayload, 0, 13); // typeIndicator = 13 (JPEG)
        WriteU32BE(dataPayload, 4, 0);  // locale = 0
        Array.Copy(jpegBytes, 0, dataPayload, 8, jpegBytes.Length);
        byte[] dataBox = WrapBox("data", dataPayload);
        return WrapBox("covr", dataBox);
    }

    static byte[] RebuildMoovWithUdta(byte[] oldMoov, byte[] udtaBox)
    {
        using (MemoryStream ms = new MemoryStream(oldMoov.Length + udtaBox.Length))
        {
            ms.Write(new byte[8], 0, 8); // placeholder header
            int pos = 8;
            while (pos + 8 <= oldMoov.Length)
            {
                uint sz32 = ReadU32BE(oldMoov, pos);
                string typ = Encoding.ASCII.GetString(oldMoov, pos + 4, 4);
                int boxSize = (sz32 == 0) ? (oldMoov.Length - pos) : (int)sz32;
                if (boxSize < 8 || pos + boxSize > oldMoov.Length) return null;
                if (typ != "udta")
                    ms.Write(oldMoov, pos, boxSize);
                pos += boxSize;
            }
            ms.Write(udtaBox, 0, udtaBox.Length);
            byte[] outBuf = ms.ToArray();
            WriteU32BE(outBuf, 0, (uint)outBuf.Length);
            outBuf[4] = (byte)'m'; outBuf[5] = (byte)'o'; outBuf[6] = (byte)'o'; outBuf[7] = (byte)'v';
            return outBuf;
        }
    }

    static void ShiftChunkOffsetsInMoov(byte[] buf, int start, int end, long delta)
    {
        int pos = start;
        while (pos + 8 <= end)
        {
            uint sz32 = ReadU32BE(buf, pos);
            string typ = Encoding.ASCII.GetString(buf, pos + 4, 4);
            int boxSize = (sz32 == 0) ? (end - pos) : (int)sz32;
            if (boxSize < 8 || pos + boxSize > end) break;
            if (typ == "trak" || typ == "mdia" || typ == "minf" || typ == "stbl")
            {
                ShiftChunkOffsetsInMoov(buf, pos + 8, pos + boxSize, delta);
            }
            else if (typ == "stco" && boxSize >= 16)
            {
                uint count = ReadU32BE(buf, pos + 12);
                int p = pos + 16;
                for (uint i = 0; i < count && p + 4 <= pos + boxSize; i++, p += 4)
                {
                    long v = ReadU32BE(buf, p) + delta;
                    if (v >= 0 && v <= uint.MaxValue) WriteU32BE(buf, p, (uint)v);
                }
            }
            else if (typ == "co64" && boxSize >= 16)
            {
                uint count = ReadU32BE(buf, pos + 12);
                int p = pos + 16;
                for (uint i = 0; i < count && p + 8 <= pos + boxSize; i++, p += 8)
                {
                    long v = ReadI64BE(buf, p) + delta;
                    if (v >= 0) WriteI64BE(buf, p, v);
                }
            }
            pos += boxSize;
        }
    }

    static byte[] WrapBox(string name4, byte[] payload)
    {
        return WrapBox(Encoding.ASCII.GetBytes(name4), payload);
    }

    static byte[] WrapBox(byte[] name4, byte[] payload)
    {
        byte[] res = new byte[8 + payload.Length];
        WriteU32BE(res, 0, (uint)res.Length);
        Array.Copy(name4, 0, res, 4, 4);
        Array.Copy(payload, 0, res, 8, payload.Length);
        return res;
    }

    static byte[] Concat(List<byte[]> parts)
    {
        int total = 0;
        for (int i = 0; i < parts.Count; i++) total += parts[i].Length;
        byte[] res = new byte[total];
        int off = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            Array.Copy(parts[i], 0, res, off, parts[i].Length);
            off += parts[i].Length;
        }
        return res;
    }

    static void CopyRange(Stream src, Stream dst, long offset, long count)
    {
        if (count <= 0) return;
        src.Position = offset;
        byte[] buf = new byte[65536];
        long rem = count;
        while (rem > 0)
        {
            int toRead = rem > buf.Length ? buf.Length : (int)rem;
            int n = src.Read(buf, 0, toRead);
            if (n <= 0) break;
            dst.Write(buf, 0, n);
            rem -= n;
        }
    }

    static bool ReadFull(Stream s, byte[] buf, int count)
    {
        int off = 0;
        while (off < count)
        {
            int n = s.Read(buf, off, count - off);
            if (n <= 0) return false;
            off += n;
        }
        return true;
    }

    static uint ReadU32BE(byte[] b, int o)
    {
        return ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
    }

    static void WriteU32BE(byte[] b, int o, uint v)
    {
        b[o] = (byte)((v >> 24) & 0xFF);
        b[o + 1] = (byte)((v >> 16) & 0xFF);
        b[o + 2] = (byte)((v >> 8) & 0xFF);
        b[o + 3] = (byte)(v & 0xFF);
    }

    static long ReadI64BE(byte[] b, int o)
    {
        return ((long)ReadU32BE(b, o) << 32) | ReadU32BE(b, o + 4);
    }

    static void WriteI64BE(byte[] b, int o, long v)
    {
        WriteU32BE(b, o, (uint)((v >> 32) & 0xFFFFFFFF));
        WriteU32BE(b, o + 4, (uint)(v & 0xFFFFFFFF));
    }
}
