using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static partial class ArtLoader
{
    static byte[] FromId3(string path)
    {
        using (FileStream fs = File.OpenRead(path))
            return ParseId3Stream(fs);
    }

    static byte[] ParseId3Stream(Stream s)
    {
        byte[] h = new byte[10];
        if (!Util.ReadFully(s, h, 10)) return null;
        if (h[0] != 'I' || h[1] != 'D' || h[2] != '3') return null;
        int ver = h[3], flags = h[5];
        int size = SyncSafe(h, 6);
        if (size <= 0 || size > 24 * 1024 * 1024) return null;
        byte[] tag = new byte[size];
        if (!Util.ReadFully(s, tag, size)) return null;
        return ParseId3Body(tag, ver, flags);
    }

    static byte[] ParseId3Bytes(byte[] raw)
    {
        if (raw == null || raw.Length < 10) return null;
        if (raw[0] != 'I' || raw[1] != 'D' || raw[2] != '3') return null;
        int ver = raw[3], flags = raw[5];
        int size = Math.Min(SyncSafe(raw, 6), raw.Length - 10);
        if (size <= 0) return null;
        byte[] tag = new byte[size];
        Array.Copy(raw, 10, tag, 0, size);
        return ParseId3Body(tag, ver, flags);
    }

    static byte[] ParseId3Body(byte[] tag, int ver, int flags)
    {
        if (tag == null || tag.Length == 0) return null;
        bool tagUnsync = (flags & 0x80) != 0;
        if (tagUnsync && ver <= 3)
            tag = RemoveUnsync(tag, 0, tag.Length);

        int size = tag.Length;
        int pos = 0;
        if ((flags & 0x40) != 0 && ver >= 3 && size > 4)
            pos += ver == 4 ? SyncSafe(tag, 0) : (int)Util.ReadU32BE(tag, 0) + 4;

        byte[] fallback = null;
        if (ver == 2)
        {
            while (pos + 6 <= size)
            {
                if (tag[pos] == 0) break;
                string id = Encoding.ASCII.GetString(tag, pos, 3);
                int fsz = (tag[pos + 3] << 16) | (tag[pos + 4] << 8) | tag[pos + 5];
                int dp = pos + 6;
                if (fsz <= 0 || dp + fsz > size) break;
                if (id == "PIC")
                {
                    int pt;
                    byte[] img = ParsePic22(tag, dp, dp + fsz, out pt);
                    if (img != null && img.Length > 0)
                    {
                        if (pt == 3) return img;
                        if (fallback == null) fallback = img;
                    }
                }
                pos = dp + fsz;
            }
            return fallback;
        }

        while (pos + 10 <= size)
        {
            if (tag[pos] == 0) break;
            string id = Encoding.ASCII.GetString(tag, pos, 4);
            int fsz;
            if (ver == 4)
            {
                int ss = SyncSafe(tag, pos + 4);
                int be = (int)Util.ReadU32BE(tag, pos + 4);
                if (ss > 0 && pos + 10 + ss <= size && (pos + 10 + ss == size || tag[pos + 10 + ss] == 0 || IsValidFrameId(tag, pos + 10 + ss)))
                    fsz = ss;
                else if (be > 0 && pos + 10 + be <= size && (pos + 10 + be == size || tag[pos + 10 + be] == 0 || IsValidFrameId(tag, pos + 10 + be)))
                    fsz = be;
                else
                    fsz = ss;
            }
            else
            {
                fsz = (int)Util.ReadU32BE(tag, pos + 4);
            }
            int frameFlags1 = tag[pos + 9];
            int dp = pos + 10;
            if (fsz <= 0 || dp + fsz > size) break;
            if (id == "APIC")
            {
                int payOff = 0;
                if (ver == 4)
                {
                    if ((frameFlags1 & 0x40) != 0) payOff += 1;
                    if ((frameFlags1 & 0x01) != 0) payOff += 4;
                }
                byte[] img = null;
                int pt = 0;
                if (ver == 4 && (tagUnsync || (frameFlags1 & 0x02) != 0))
                {
                    if (payOff < fsz)
                    {
                        byte[] unsynced = RemoveUnsync(tag, dp + payOff, fsz - payOff);
                        img = ParseApic(unsynced, 0, unsynced.Length, out pt);
                    }
                }
                else
                {
                    if (dp + payOff < dp + fsz)
                        img = ParseApic(tag, dp + payOff, dp + fsz, out pt);
                }
                if (img != null && img.Length > 0)
                {
                    if (pt == 3) return img;
                    if (fallback == null) fallback = img;
                }
            }
            pos = dp + fsz;
        }
        return fallback;
    }

    static byte[] ParsePic22(byte[] b, int p, int end, out int picType)
    {
        picType = 0;
        if (p + 6 >= end) return null;
        int enc = b[p];
        // b[p+1..p+3] is 3-char format (JPG/PNG), b[p+4] is picture type
        picType = b[p + 4];
        int i = p + 5;
        if (enc == 0 || enc == 3)
        {
            while (i < end && b[i] != 0) i++;
            i++;
        }
        else
        {
            while (i + 1 < end && !(b[i] == 0 && b[i + 1] == 0)) i += 2;
            i += 2;
        }
        if (i >= end) return null;
        byte[] img = new byte[end - i];
        Array.Copy(b, i, img, 0, img.Length);
        return img;
    }

    static byte[] ParseApic(byte[] b, int p, int end, out int picType)
    {
        picType = 0;
        if (p + 3 >= end) return null;
        int enc = b[p];
        int i = p + 1;
        while (i < end && b[i] != 0) i++;   // mime
        if (i + 1 >= end) return null;
        picType = b[i + 1];
        i += 2;                              // terminator + picture type
        if (enc == 0 || enc == 3)
        {
            while (i < end && b[i] != 0) i++;
            i++;
        }
        else
        {
            while (i + 1 < end && !(b[i] == 0 && b[i + 1] == 0)) i += 2;
            i += 2;
        }
        if (i >= end) return null;
        byte[] img = new byte[end - i];
        Array.Copy(b, i, img, 0, img.Length);
        return img;
    }

    static bool FindMp4Box(FileStream fs, long start, long end, string target, out long childStart, out long childEnd)
    {
        childStart = 0;
        childEnd = 0;
        long pos = start;
        byte[] hdr = new byte[8];
        byte[] ext = new byte[8];
        while (pos + 8 <= end)
        {
            fs.Position = pos;
            if (!Util.ReadFully(fs, hdr, 8)) break;
            uint sz32 = (uint)(int)Util.ReadU32BE(hdr, 0);
            string name = Encoding.ASCII.GetString(hdr, 4, 4);
            long boxSize;
            int hdrSize = 8;
            if (sz32 == 1)
            {
                if (!Util.ReadFully(fs, ext, 8)) break;
                boxSize = BE64(ext, 0);
                hdrSize = 16;
            }
            else if (sz32 == 0)
            {
                boxSize = end - pos;
            }
            else
            {
                boxSize = sz32;
            }
            if (boxSize < hdrSize || pos + boxSize > end) break;
            if (name == target)
            {
                childStart = pos + hdrSize;
                childEnd = pos + boxSize;
                return true;
            }
            pos += boxSize;
        }
        return false;
    }

    static byte[] FromMp4(string path)
    {
        using (FileStream fs = File.OpenRead(path))
        {
            long fLen = fs.Length;
            long moovS, moovE, udtaS, udtaE, metaS, metaE, ilstS, ilstE, covrS, covrE, dataS, dataE;
            if (FindMp4Box(fs, 0, fLen, "moov", out moovS, out moovE) &&
                FindMp4Box(fs, moovS, moovE, "udta", out udtaS, out udtaE) &&
                FindMp4Box(fs, udtaS, udtaE, "meta", out metaS, out metaE))
            {
                bool hasIlst = (metaS + 4 <= metaE && FindMp4Box(fs, metaS + 4, metaE, "ilst", out ilstS, out ilstE)) ||
                               FindMp4Box(fs, metaS, metaE, "ilst", out ilstS, out ilstE);
                if (hasIlst &&
                    FindMp4Box(fs, ilstS, ilstE, "covr", out covrS, out covrE) &&
                    FindMp4Box(fs, covrS, covrE, "data", out dataS, out dataE))
                {
                    long payLen = (dataE - dataS) - 8;
                    if (payLen > 0 && payLen <= 24 * 1024 * 1024)
                    {
                        fs.Position = dataS + 8;
                        byte[] img = new byte[(int)payLen];
                        if (Util.ReadFully(fs, img, img.Length)) return img;
                    }
                }
            }
        }
        if (new FileInfo(path).Length > 32L * 1024 * 1024) return null;
        byte[] b = File.ReadAllBytes(path);
        for (int i = 4; i + 24 < b.Length; i++)
        {
            if (b[i] == 'c' && b[i + 1] == 'o' && b[i + 2] == 'v' && b[i + 3] == 'r')
            {
                int dsz = (int)Util.ReadU32BE(b, i + 4);
                if (b[i + 8] == 'd' && b[i + 9] == 'a' && b[i + 10] == 't' && b[i + 11] == 'a' &&
                    dsz > 16 && (long)i + 4 + dsz <= b.Length)
                {
                    byte[] img = new byte[dsz - 16];
                    Array.Copy(b, i + 20, img, 0, img.Length);
                    return img;
                }
            }
        }
        return null;
    }

    static byte[] ParseFlacPictureBlock(byte[] blk, out int picType)
    {
        picType = 0;
        if (blk == null || blk.Length < 32) return null;
        picType = (int)Util.ReadU32BE(blk, 0);
        int p = 4;
        if (p + 4 > blk.Length) return null;
        int mimeLen = (int)Util.ReadU32BE(blk, p);
        if (mimeLen < 0 || p + 4 + mimeLen > blk.Length) return null;
        p += 4 + mimeLen;
        if (p + 4 > blk.Length) return null;
        int descLen = (int)Util.ReadU32BE(blk, p);
        if (descLen < 0 || p + 4 + descLen > blk.Length) return null;
        p += 4 + descLen;
        p += 16; // width, height, depth, colours
        if (p + 4 > blk.Length) return null;
        int dl = (int)Util.ReadU32BE(blk, p);
        p += 4;
        if (dl <= 0 || p + dl > blk.Length) return null;
        byte[] img = new byte[dl];
        Array.Copy(blk, p, img, 0, dl);
        return img;
    }

    static byte[] FromFlac(string path)
    {
        byte[] fallback = null;
        using (FileStream fs = File.OpenRead(path))
        {
            byte[] sig = new byte[4];
            if (!Util.ReadFully(fs, sig, 4) || sig[0] != 'f' || sig[1] != 'L' || sig[2] != 'a' || sig[3] != 'C') return null;
            while (true)
            {
                int hb = fs.ReadByte();
                if (hb < 0) break;
                bool last = (hb & 0x80) != 0;
                int type = hb & 0x7F;
                byte[] l = new byte[3];
                if (!Util.ReadFully(fs, l, 3)) break;
                int len = (l[0] << 16) | (l[1] << 8) | l[2];
                if (type == 6)
                {
                    if (len <= 0 || len > 24 * 1024 * 1024) break;
                    byte[] blk = new byte[len];
                    if (!Util.ReadFully(fs, blk, len)) break;
                    int pt;
                    byte[] img = ParseFlacPictureBlock(blk, out pt);
                    if (img != null && img.Length > 0)
                    {
                        if (pt == 3) return img;
                        if (fallback == null) fallback = img;
                    }
                }
                else
                {
                    fs.Seek(len, SeekOrigin.Current);
                }
                if (last) break;
            }
        }
        return fallback;
    }

    static byte[] FromOgg(string path)
    {
        using (FileStream fs = File.OpenRead(path))
        using (MemoryStream pkt = new MemoryStream())
        {
            byte[] pageHdr = new byte[27];
            for (int page = 0; page < 24; page++)
            {
                if (!Util.ReadFully(fs, pageHdr, 27)) break;
                if (pageHdr[0] != 'O' || pageHdr[1] != 'g' || pageHdr[2] != 'g' || pageHdr[3] != 'S') break;
                int segCount = pageHdr[26];
                byte[] segs = new byte[segCount];
                if (segCount > 0 && !Util.ReadFully(fs, segs, segCount)) break;
                for (int s = 0; s < segCount; s++)
                {
                    int segLen = segs[s];
                    if (segLen > 0)
                    {
                        byte[] chunk = new byte[segLen];
                        if (!Util.ReadFully(fs, chunk, segLen)) return null;
                        if (pkt.Length + chunk.Length <= 24 * 1024 * 1024)
                            pkt.Write(chunk, 0, chunk.Length);
                    }
                    if (segLen < 255)
                    {
                        byte[] pBytes = pkt.ToArray();
                        pkt.SetLength(0);
                        int cOff = -1;
                        if (pBytes.Length > 8 && pBytes[0] == 'O' && pBytes[1] == 'p' && pBytes[2] == 'u' && pBytes[3] == 's' &&
                            pBytes[4] == 'T' && pBytes[5] == 'a' && pBytes[6] == 'g' && pBytes[7] == 's')
                            cOff = 8;
                        else if (pBytes.Length > 7 && pBytes[0] == 3 && pBytes[1] == 'v' && pBytes[2] == 'o' && pBytes[3] == 'r' &&
                                 pBytes[4] == 'b' && pBytes[5] == 'i' && pBytes[6] == 's')
                            cOff = 7;

                        if (cOff > 0)
                        {
                            byte[] img = ParseVorbisCommentArt(pBytes, cOff);
                            if (img != null && img.Length > 0) return img;
                        }
                    }
                }
            }
        }
        return null;
    }

    static byte[] ParseVorbisCommentArt(byte[] buf, int off)
    {
        if (off + 4 > buf.Length) return null;
        int vendorLen = LE32(buf, off);
        int p = off + 4;
        if (vendorLen < 0 || p + vendorLen + 4 > buf.Length) return null;
        p += vendorLen;
        int count = LE32(buf, p);
        p += 4;
        if (count < 0 || count > 2048) return null;

        byte[] fallback = null;
        for (int i = 0; i < count && p + 4 <= buf.Length; i++)
        {
            int len = LE32(buf, p);
            p += 4;
            if (len < 0 || p + len > buf.Length) break;
            if (len > 23)
            {
                string prefix = Encoding.ASCII.GetString(buf, p, Math.Min(24, len));
                if (prefix.StartsWith("METADATA_BLOCK_PICTURE=", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        string b64 = Encoding.ASCII.GetString(buf, p + 23, len - 23).Trim();
                        byte[] raw = Convert.FromBase64String(b64);
                        int pt;
                        byte[] img = ParseFlacPictureBlock(raw, out pt);
                        if (img != null && img.Length > 0)
                        {
                            if (pt == 3) return img;
                            if (fallback == null) fallback = img;
                        }
                    }
                    catch { }
                }
                else if (fallback == null && prefix.StartsWith("COVERART=", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        string b64 = Encoding.ASCII.GetString(buf, p + 9, len - 9).Trim();
                        byte[] img = Convert.FromBase64String(b64);
                        if (img != null && img.Length > 0) fallback = img;
                    }
                    catch { }
                }
            }
            p += len;
        }
        return fallback;
    }

    static byte[] FromWav(string path)
    {
        using (FileStream fs = File.OpenRead(path))
        {
            byte[] riff = new byte[12];
            if (!Util.ReadFully(fs, riff, 12)) return null;
            if (Encoding.ASCII.GetString(riff, 0, 4) != "RIFF" || Encoding.ASCII.GetString(riff, 8, 4) != "WAVE") return null;
            long fLen = fs.Length;
            byte[] chHdr = new byte[8];
            while (fs.Position + 8 <= fLen)
            {
                if (!Util.ReadFully(fs, chHdr, 8)) break;
                string id = Encoding.ASCII.GetString(chHdr, 0, 4);
                uint sz = (uint)LE32(chHdr, 4);
                long dataStart = fs.Position;
                if (string.Equals(id, "id3 ", StringComparison.OrdinalIgnoreCase))
                {
                    if (sz >= 10 && sz <= 24 * 1024 * 1024 && dataStart + sz <= fLen)
                    {
                        byte[] raw = new byte[(int)sz];
                        if (Util.ReadFully(fs, raw, raw.Length))
                        {
                            byte[] img = ParseId3Bytes(raw);
                            if (img != null && img.Length > 0) return img;
                        }
                    }
                }
                long skip = (long)sz + (sz & 1);
                if (dataStart + skip > fLen || skip < 0) break;
                fs.Position = dataStart + skip;
            }
        }
        return null;
    }

    static byte[] FromWma(string path)
    {
        byte[] buf;
        using (FileStream fs = File.OpenRead(path))
        {
            int cap = (int)Math.Min(fs.Length, 4L * 1024 * 1024);
            if (cap < 64) return null;
            buf = new byte[cap];
            if (!Util.ReadFully(fs, buf, cap)) return null;
        }
        // Check ASF Header Object GUID: 30 26 B2 75 8E 66 CF 11 A6 D9 00 AA 00 62 CE 6C
        if (buf[0] != 0x30 || buf[1] != 0x26 || buf[2] != 0xB2 || buf[3] != 0x75) return null;
        byte[] pat = Encoding.Unicode.GetBytes("WM/Picture");
        for (int i = 30; i + pat.Length + 16 < buf.Length; i++)
        {
            bool match = true;
            for (int k = 0; k < pat.Length; k++)
            {
                if (buf[i + k] != pat[k]) { match = false; break; }
            }
            if (!match) continue;
            int searchEnd = Math.Min(buf.Length - 8, i + pat.Length + 2048);
            for (int j = i + pat.Length; j < searchEnd; j++)
            {
                if ((buf[j] == 0xFF && buf[j + 1] == 0xD8 && buf[j + 2] == 0xFF) ||
                    (buf[j] == 0x89 && buf[j + 1] == 0x50 && buf[j + 2] == 0x4E && buf[j + 3] == 0x47))
                {
                    if (j >= 5)
                    {
                        // ASF WM_PICTURE often places 4-byte dataLen right before mime/desc strings, so check if we can extract bounded JPEG/PNG
                        int imgEnd = FindImagePayloadEnd(buf, j);
                        if (imgEnd > j + 16)
                        {
                            byte[] img = new byte[imgEnd - j];
                            Array.Copy(buf, j, img, 0, img.Length);
                            return img;
                        }
                    }
                }
            }
        }
        return null;
    }

    static int FindImagePayloadEnd(byte[] buf, int start)
    {
        if (start + 4 > buf.Length) return -1;
        if (buf[start] == 0x89 && buf[start + 1] == 0x50 && buf[start + 2] == 0x4E && buf[start + 3] == 0x47)
        {
            // Look for PNG IEND chunk: 49 45 4E 44 AE 42 60 82
            for (int i = start + 8; i + 8 <= buf.Length; i++)
            {
                if (buf[i] == 0x49 && buf[i + 1] == 0x45 && buf[i + 2] == 0x4E && buf[i + 3] == 0x44 &&
                    buf[i + 4] == 0xAE && buf[i + 5] == 0x42 && buf[i + 6] == 0x60 && buf[i + 7] == 0x82)
                    return i + 8;
            }
        }
        else if (buf[start] == 0xFF && buf[start + 1] == 0xD8 && buf[start + 2] == 0xFF)
        {
            for (int i = start + 4; i + 2 <= buf.Length; i++)
            {
                if (buf[i] == 0xFF && buf[i + 1] == 0xD9)
                    return i + 2;
            }
        }
        return -1;
    }
}
