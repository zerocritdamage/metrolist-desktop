using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// ============================================================================
//  Pure-C# Kuromoji 0.9.0 IPADIC Viterbi Tokenizer + Verified Downloader
//
//  Ported from Atilika Kuromoji 0.9.0 (Apache License 2.0):
//    https://github.com/atilika/kuromoji
//  Uses mecab-ipadic-2.7.0-20070801 binary dictionaries (downloaded on demand
//  from Maven Central with SHA-256 verification into %APPDATA%\Metrolist).
// ============================================================================

internal sealed class KuromojiToken
{
    public string Surface;
    public int Start;
    public int Length;
    public string Pos1;
    public string Pos2;
    public string Reading;
    public string Pronunciation;
    public bool IsKnown;
}

static partial class KuromojiTokenizer
{
    const string Version = "0.9.0";
    const string ExpectedSha256 = "24909fd751c0b439f7af5131b080eb65bc85062f0c4977ca4a71c76abe74e0b6";
    const string DownloadUrl = "https://repo.maven.apache.org/maven2/com/atilika/kuromoji/kuromoji-ipadic/0.9.0/kuromoji-ipadic-0.9.0.jar";
    const string ResourceRoot = "com/atilika/kuromoji/ipadic/";
    const string ReadyMarker = ".ready";
    const string ManifestFile = "manifest";

    const long MaxArtifactBytes = 20L * 1024 * 1024;
    const long MaxDictionaryBytes = 40L * 1024 * 1024;
    const long MaxDictionaryFileBytes = 15L * 1024 * 1024;
    const int DownloadTimeoutMs = 15000;
    const int ReadWriteTimeoutMs = 30000;

    static readonly string[] RequiredFiles = new string[]
    {
        "characterDefinitions.bin",
        "connectionCosts.bin",
        "doubleArrayTrie.bin",
        "tokenInfoDictionary.bin",
        "tokenInfoFeaturesMap.bin",
        "tokenInfoPartOfSpeechMap.bin",
        "tokenInfoTargetMap.bin",
        "unknownDictionary.bin"
    };

    static readonly object engineLock = new object();
    static readonly object installLock = new object();
    static volatile Engine engine;
    static long lastUsedTicksUtc = 0L;
    static DateTime lastInstallFailUtc = DateTime.MinValue;

    public static bool IsLoaded { get { return engine != null; } }
    public static bool IsInstalled { get { return GetInstalledDirectory() != null; } }
    public static long EstimatedMemoryBytes { get { return engine != null ? 36L * 1024L * 1024L : 0L; } }

    static void TouchLastUsed()
    {
        Interlocked.Exchange(ref lastUsedTicksUtc, DateTime.UtcNow.Ticks);
    }

    public static bool Unload()
    {
        lock (engineLock)
        {
            if (engine == null) return false;
            engine = null;
            Interlocked.Exchange(ref lastUsedTicksUtc, 0L);
            return true;
        }
    }

    public static bool UnloadIfIdle(TimeSpan maxIdle)
    {
        if (engine == null) return false;
        long last = Interlocked.Read(ref lastUsedTicksUtc);
        if (last > 0L && DateTime.UtcNow.Ticks - last >= maxIdle.Ticks)
            return Unload();
        return false;
    }

    public static bool TryLoadIfInstalled()
    {
        if (engine != null)
        {
            TouchLastUsed();
            return true;
        }
        lock (engineLock)
        {
            if (engine != null)
            {
                TouchLastUsed();
                return true;
            }
            string dir = GetInstalledDirectory();
            if (dir == null) return false;
            try
            {
                engine = Engine.Load(dir);
                if (engine != null) TouchLastUsed();
                return engine != null;
            }
            catch
            {
                return false;
            }
        }
    }

    public static bool EnsureInstalledAndLoaded()
    {
        if (engine != null)
        {
            TouchLastUsed();
            return true;
        }
        if (TryLoadIfInstalled()) return true;
        string dir = EnsureInstalled();
        if (dir == null) return false;
        lock (engineLock)
        {
            if (engine != null)
            {
                TouchLastUsed();
                return true;
            }
            try
            {
                engine = Engine.Load(dir);
                if (engine != null) TouchLastUsed();
                return engine != null;
            }
            catch
            {
                return false;
            }
        }
    }

    public static List<KuromojiToken> Tokenize(string text)
    {
        Engine eng = engine;
        if (eng == null || text == null) return null;
        TouchLastUsed();
        return eng.Tokenize(text);
    }

    // ------------------------------------------------------------------------
    //  Dictionary Installer (mirrors upstream JapaneseDictionaryInstaller.kt)
    // ------------------------------------------------------------------------
    static string GetStorageDirectory()
    {
        return Path.Combine(AppWindow.SharedRuntimeDir(), "japanese-dictionary");
    }

    static string GetTargetDirectory()
    {
        return Path.Combine(GetStorageDirectory(), "ipadic-" + Version + "-" + ExpectedSha256.Substring(0, 12));
    }

    static string GetInstalledDirectory()
    {
        string dir = GetTargetDirectory();
        return IsDirInstalled(dir) ? dir : null;
    }

    static bool IsDirInstalled(string dir)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
        try
        {
            if (!File.Exists(Path.Combine(dir, ReadyMarker))) return false;
            string manifestPath = Path.Combine(dir, ManifestFile);
            if (!File.Exists(manifestPath)) return false;
            string expectedManifest = Version + "\n" + ExpectedSha256 + "\n";
            string actualManifest = File.ReadAllText(manifestPath, Encoding.UTF8).Replace("\r\n", "\n");
            if (actualManifest != expectedManifest) return false;
            for (int i = 0; i < RequiredFiles.Length; i++)
            {
                FileInfo fi = new FileInfo(Path.Combine(dir, RequiredFiles[i]));
                if (!fi.Exists || fi.Length < 1 || fi.Length > MaxDictionaryFileBytes) return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    static string EnsureInstalled()
    {
        lock (installLock)
        {
            string existing = GetInstalledDirectory();
            if (existing != null) return existing;
            if (lastInstallFailUtc != DateTime.MinValue && (DateTime.UtcNow - lastInstallFailUtc).TotalSeconds < 60.0)
                return null;

            string storageDir = GetStorageDirectory();
            string target = GetTargetDirectory();
            string staging = Path.Combine(storageDir, ".ipadic-" + Guid.NewGuid().ToString("D") + ".tmp");
            try
            {
                Directory.CreateDirectory(storageDir);
                RemoveStaleStagingDirectories(storageDir);
                if (Directory.Exists(target)) Directory.Delete(target, true);
                Directory.CreateDirectory(staging);

                string archivePath = Path.Combine(staging, "dictionary.jar");
                DownloadVerifiedArchive(archivePath);
                ExtractRequiredEntries(archivePath, staging);
                try { File.Delete(archivePath); } catch { }

                File.WriteAllText(Path.Combine(staging, ManifestFile), Version + "\n" + ExpectedSha256 + "\n", Encoding.UTF8);
                File.WriteAllText(Path.Combine(staging, ReadyMarker), "", Encoding.UTF8);

                Directory.Move(staging, target);
                if (IsDirInstalled(target))
                {
                    lastInstallFailUtc = DateTime.MinValue;
                    return target;
                }
            }
            catch
            {
                lastInstallFailUtc = DateTime.UtcNow;
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            }
            lastInstallFailUtc = DateTime.UtcNow;
            return null;
        }
    }

    static void RemoveStaleStagingDirectories(string storageDir)
    {
        try
        {
            string[] dirs = Directory.GetDirectories(storageDir, ".ipadic-*.tmp");
            for (int i = 0; i < dirs.Length; i++)
            {
                string name = Path.GetFileName(dirs[i]);
                if (name.StartsWith(".ipadic-") && name.EndsWith(".tmp"))
                {
                    string guidPart = name.Substring(".ipadic-".Length, name.Length - ".ipadic-".Length - ".tmp".Length);
                    Guid g;
                    if (Guid.TryParse(guidPart, out g))
                    {
                        try { Directory.Delete(dirs[i], true); } catch { }
                    }
                }
            }
        }
        catch { }
    }

    static void DownloadVerifiedArchive(string destinationPath)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(DownloadUrl);
        req.Method = "GET";
        req.AllowAutoRedirect = false;
        req.Timeout = DownloadTimeoutMs;
        req.ReadWriteTimeout = ReadWriteTimeoutMs;
        req.UserAgent = "Metrolist/1.0";

        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        {
            if (resp.StatusCode != HttpStatusCode.OK)
                throw new IOException("Dictionary download failed with HTTP " + (int)resp.StatusCode);
            if (resp.ContentLength > MaxArtifactBytes)
                throw new IOException("Dictionary archive exceeds size limit");

            using (Stream input = resp.GetResponseStream())
            using (FileStream output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] buffer = new byte[8192];
                long total = 0;
                DateTime started = DateTime.UtcNow;
                while (true)
                {
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read <= 0) break;
                    if ((DateTime.UtcNow - started).TotalMilliseconds > 90000.0)
                        throw new IOException("Dictionary download timed out");
                    total += read;
                    if (total > MaxArtifactBytes)
                        throw new IOException("Dictionary archive exceeds size limit");
                    sha.TransformBlock(buffer, 0, read, null, 0);
                    output.Write(buffer, 0, read);
                }
                sha.TransformFinalBlock(buffer, 0, 0);
                StringBuilder hex = new StringBuilder(64);
                byte[] hash = sha.Hash;
                for (int i = 0; i < hash.Length; i++)
                    hex.Append(hash[i].ToString("x2"));
                if (!string.Equals(hex.ToString(), ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Dictionary archive checksum mismatch");
            }
        }
    }

    static void ExtractRequiredEntries(string archivePath, string stagingDir)
    {
        HashSet<string> needed = new HashSet<string>(RequiredFiles, StringComparer.Ordinal);
        HashSet<string> extracted = new HashSet<string>(StringComparer.Ordinal);
        long totalBytes = 0;

        using (ZipArchive zip = ZipFile.OpenRead(archivePath))
        {
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string fullName = entry.FullName.Replace('\\', '/');
                if (!fullName.StartsWith(ResourceRoot, StringComparison.Ordinal)) continue;
                string relName = fullName.Substring(ResourceRoot.Length);
                if (!needed.Contains(relName)) continue;

                string destPath = Path.Combine(stagingDir, relName);
                long entryBytes = 0;
                using (Stream zin = entry.Open())
                using (FileStream fout = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[8192];
                    while (true)
                    {
                        int n = zin.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        entryBytes += n;
                        totalBytes += n;
                        if (entryBytes > MaxDictionaryFileBytes || totalBytes > MaxDictionaryBytes)
                            throw new IOException("Dictionary extracted payload exceeds size limit");
                        fout.Write(buf, 0, n);
                    }
                }
                extracted.Add(relName);
            }
        }
        if (extracted.Count != RequiredFiles.Length)
            throw new IOException("Dictionary archive is missing required files");
    }

    // ------------------------------------------------------------------------
    //  Big-Endian Binary Stream Helpers (Java DataInputStream / NIO ByteBuffer)
    // ------------------------------------------------------------------------
    static void ReadExact(Stream s, byte[] buf, int offset, int count)
    {
        int readTotal = 0;
        while (readTotal < count)
        {
            int n = s.Read(buf, offset + readTotal, count - readTotal);
            if (n <= 0) throw new EndOfStreamException();
            readTotal += n;
        }
    }

    static byte[] ReadExactBytes(Stream s, int count)
    {
        byte[] buf = new byte[count];
        ReadExact(s, buf, 0, count);
        return buf;
    }

    static int ReadInt32BE(byte[] b, int off)
    {
        return (b[off] << 24) | (b[off + 1] << 16) | (b[off + 2] << 8) | b[off + 3];
    }

    static short ReadInt16BE(byte[] b, int off)
    {
        return (short)((b[off] << 8) | b[off + 1]);
    }

    static int ReadInt32BE(Stream s)
    {
        byte[] b = ReadExactBytes(s, 4);
        return ReadInt32BE(b, 0);
    }

    static int ReadUInt16BE(Stream s)
    {
        byte[] b = ReadExactBytes(s, 2);
        return (b[0] << 8) | b[1];
    }

    static bool ReadBoolean(Stream s)
    {
        int v = s.ReadByte();
        if (v < 0) throw new EndOfStreamException();
        return v != 0;
    }

    static byte[] ReadByteBuffer(Stream s)
    {
        int size = ReadInt32BE(s);
        return ReadExactBytes(s, size);
    }

    static int[] ReadIntArray(Stream s)
    {
        int len = ReadInt32BE(s);
        byte[] raw = ReadExactBytes(s, len * 4);
        int[] arr = new int[len];
        for (int i = 0; i < len; i++)
            arr[i] = ReadInt32BE(raw, i * 4);
        return arr;
    }

    static int[][] ReadIntArray2D(Stream s)
    {
        int len = ReadInt32BE(s);
        int[][] arr = new int[len][];
        for (int i = 0; i < len; i++)
            arr[i] = ReadIntArray(s);
        return arr;
    }

    static int[][] ReadSparseIntArray2D(Stream s)
    {
        int len = ReadInt32BE(s);
        int[][] arr = new int[len][];
        while (true)
        {
            int idx = ReadInt32BE(s);
            if (idx < 0) break;
            arr[idx] = ReadIntArray(s);
        }
        return arr;
    }

    static string ReadModifiedUtf8(Stream s)
    {
        int byteLen = ReadUInt16BE(s);
        if (byteLen == 0) return "";
        byte[] b = ReadExactBytes(s, byteLen);
        return DecodeModifiedUtf8(b);
    }

    static string DecodeModifiedUtf8(byte[] b)
    {
        // Java DataInput.readUTF encodes '\0' as 0xC0 0x80 and everything else as standard UTF-8 (BMP / surrogate pairs).
        for (int i = 0; i + 1 < b.Length; i++)
        {
            if (b[i] == 0xC0 && b[i + 1] == 0x80)
            {
                StringBuilder sb = new StringBuilder(b.Length);
                int pos = 0;
                while (pos < b.Length)
                {
                    if (pos + 1 < b.Length && b[pos] == 0xC0 && b[pos + 1] == 0x80)
                    {
                        sb.Append('\0');
                        pos += 2;
                    }
                    else
                    {
                        int start = pos;
                        while (pos < b.Length && !(pos + 1 < b.Length && b[pos] == 0xC0 && b[pos + 1] == 0x80))
                            pos++;
                        sb.Append(Encoding.UTF8.GetString(b, start, pos - start));
                    }
                }
                return sb.ToString();
            }
        }
        return Encoding.UTF8.GetString(b);
    }

    static string[] ReadStringArray(Stream s)
    {
        int len = ReadInt32BE(s);
        string[] arr = new string[len];
        for (int i = 0; i < len; i++)
            arr[i] = ReadModifiedUtf8(s);
        return arr;
    }

    static string[][] ReadStringArray2D(Stream s)
    {
        int len = ReadInt32BE(s);
        string[][] arr = new string[len][];
        for (int i = 0; i < len; i++)
            arr[i] = ReadStringArray(s);
        return arr;
    }
}
