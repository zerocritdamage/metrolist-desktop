using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Minimal pure-C# protobuf wire format encoder and decoder for ListenTogetherService
static partial class ListenTogetherService
{
    // ---- Minimal Pure-C# Protobuf Wire Format Encoder / Decoder ----
    private static byte[] ProtoWriteVarint(ulong val)
    {
        List<byte> b = new List<byte>();
        while (val >= 0x80)
        {
            b.Add((byte)((val & 0x7F) | 0x80));
            val >>= 7;
        }
        b.Add((byte)val);
        return b.ToArray();
    }

    private static byte[] ProtoWriteVarintField(int fieldNum, ulong val)
    {
        List<byte> b = new List<byte>();
        b.AddRange(ProtoWriteVarint((ulong)((fieldNum << 3) | 0)));
        b.AddRange(ProtoWriteVarint(val));
        return b.ToArray();
    }

    private static byte[] ProtoWriteBytes(int fieldNum, byte[] data)
    {
        if (data == null) data = new byte[0];
        List<byte> b = new List<byte>();
        b.AddRange(ProtoWriteVarint((ulong)((fieldNum << 3) | 2)));
        b.AddRange(ProtoWriteVarint((ulong)data.Length));
        b.AddRange(data);
        return b.ToArray();
    }

    private static byte[] ProtoWriteString(int fieldNum, string str)
    {
        return ProtoWriteBytes(fieldNum, Encoding.UTF8.GetBytes(str ?? ""));
    }

    private static Dictionary<int, List<byte[]>> ProtoParse(byte[] buf)
    {
        Dictionary<int, List<byte[]>> fields = new Dictionary<int, List<byte[]>>();
        if (buf == null) return fields;
        int i = 0;
        while (i < buf.Length)
        {
            ulong tag = ReadVarint(buf, ref i);
            int fieldNum = (int)(tag >> 3);
            int wireType = (int)(tag & 7);
            if (fieldNum <= 0) break;

            byte[] valBytes = null;
            if (wireType == 0)
            {
                ulong v = ReadVarint(buf, ref i);
                valBytes = BitConverter.GetBytes(v);
            }
            else if (wireType == 2)
            {
                int len = (int)ReadVarint(buf, ref i);
                if (len < 0 || i + len > buf.Length) break;
                valBytes = new byte[len];
                Array.Copy(buf, i, valBytes, 0, len);
                i += len;
            }
            else if (wireType == 1)
            {
                if (i + 8 > buf.Length) break;
                valBytes = new byte[8];
                Array.Copy(buf, i, valBytes, 0, 8);
                i += 8;
            }
            else if (wireType == 5)
            {
                if (i + 4 > buf.Length) break;
                valBytes = new byte[4];
                Array.Copy(buf, i, valBytes, 0, 4);
                i += 4;
            }
            else break;

            List<byte[]> list;
            if (!fields.TryGetValue(fieldNum, out list))
            {
                list = new List<byte[]>();
                fields[fieldNum] = list;
            }
            list.Add(valBytes);
        }
        return fields;
    }

    private static ulong ReadVarint(byte[] buf, ref int i)
    {
        ulong result = 0;
        int shift = 0;
        while (i < buf.Length)
        {
            byte b = buf[i++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
        }
        return result;
    }

    private static string ProtoGetString(Dictionary<int, List<byte[]>> f, int num)
    {
        byte[] b = ProtoGetBytes(f, num);
        return b == null ? "" : Encoding.UTF8.GetString(b);
    }

    private static byte[] ProtoGetBytes(Dictionary<int, List<byte[]>> f, int num)
    {
        List<byte[]> l;
        if (f != null && f.TryGetValue(num, out l) && l.Count > 0) return l[0];
        return null;
    }

    private static ulong ProtoGetVarint(Dictionary<int, List<byte[]>> f, int num)
    {
        byte[] b = ProtoGetBytes(f, num);
        if (b == null || b.Length < 8) return 0;
        return BitConverter.ToUInt64(b, 0);
    }
}
