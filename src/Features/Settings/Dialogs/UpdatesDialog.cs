using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

sealed class AppUpdateReleaseInfo
{
    public string Tag = "";
    public string VersionDisplay = "";
    public string ReleaseTitle = "";
    public string PublishedDate = "";
    public string Body = "";
    public string HtmlUrl = "";
    public string AssetUrl = "";
    public string AssetName = "";
    public long AssetSizeBytes;
    public string ChecksumUrl = "";
    public bool IsUpdateAvailable;
    public DateTime CheckedAtUtc = DateTime.MinValue;
}

// GitHub Releases update checker & portable self-updater for zerocritdamage/metrolist-desktop.
static class UpdatesDialog
{
    public static string StripLeadingV(string ver)
    {
        if (string.IsNullOrWhiteSpace(ver)) return "";
        string s = ver.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            s = s.Substring(1).Trim();
        return s;
    }

    public static string FormatByteSize(long bytes)
    {
        if (bytes <= 0L) return "\u2014";
        if (bytes >= 1048576L)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / 1048576.0);
        if (bytes >= 1024L)
            return string.Format(CultureInfo.InvariantCulture, "{0:0} KB", bytes / 1024.0);
        return bytes.ToString(CultureInfo.InvariantCulture) + " B";
    }

    public static string FormatCheckTime(DateTime utc)
    {
        if (utc == DateTime.MinValue) return "Never";
        DateTime local = utc.Kind == DateTimeKind.Utc ? utc.ToLocalTime() : utc;
        if (local.Date == DateTime.Now.Date)
            return local.ToString("h:mm tt", CultureInfo.InvariantCulture);
        return local.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture);
    }

    static int[] ParseVersionParts(string ver)
    {
        int[] parts = new int[4];
        string s = StripLeadingV(ver);
        if (s.Length == 0) return parts;
        int dash = s.IndexOf('-');
        if (dash >= 0) s = s.Substring(0, dash);
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s.Substring(0, plus);
        string[] segs = s.Split('.');
        for (int i = 0; i < Math.Min(4, segs.Length); i++)
        {
            int digitsEnd = 0;
            while (digitsEnd < segs[i].Length && char.IsDigit(segs[i][digitsEnd])) digitsEnd++;
            int val;
            if (digitsEnd > 0 && int.TryParse(segs[i].Substring(0, digitsEnd), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                parts[i] = val;
        }
        return parts;
    }

    public static int CompareVersionStrings(string localVer, string remoteTag)
    {
        int[] a = ParseVersionParts(localVer);
        int[] b = ParseVersionParts(remoteTag);
        for (int i = 0; i < 4; i++)
        {
            if (a[i] < b[i]) return -1;
            if (a[i] > b[i]) return 1;
        }
        return 0;
    }

    public static string ComputeFileSha256Hex(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            byte[] hash = sha.ComputeHash(fs);
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }
    }

    public static string ParseExpectedSha256(string sumsText, string targetName)
    {
        if (string.IsNullOrEmpty(sumsText) || string.IsNullOrEmpty(targetName)) return null;
        string want = Path.GetFileName(targetName);
        string[] lines = sumsText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length < 66) continue;
            string hex = line.Substring(0, 64);
            bool allHex = true;
            for (int j = 0; j < 64; j++)
            {
                char c = hex[j];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) { allHex = false; break; }
            }
            if (!allHex) continue;
            string rest = line.Substring(64).Trim();
            if (rest.StartsWith("*", StringComparison.Ordinal)) rest = rest.Substring(1).Trim();
            if (string.Equals(Path.GetFileName(rest), want, StringComparison.OrdinalIgnoreCase))
                return hex.ToLowerInvariant();
        }
        return null;
    }

    static bool VerifyDownloadedExeFile(string path)
    {
        return SecurityHelpers.IsValidPeFile(path, 65536L);
    }

    static string HttpGetJson(string url)
    {
        return Util.HttpGetText(url, "application/vnd.github+json", 12000);
    }

    static long ReadAssetSize(Dictionary<string, object> asset)
    {
        if (asset == null || !asset.ContainsKey("size") || asset["size"] == null) return 0L;
        try { return Math.Max(0L, Convert.ToInt64(asset["size"], CultureInfo.InvariantCulture)); }
        catch { return 0L; }
    }

    static void PickReleaseAsset(Dictionary<string, object> root,
        out string assetUrl, out string assetName, out long assetSizeBytes, out string shaUrl)
    {
        assetUrl = null;
        assetName = null;
        assetSizeBytes = 0L;
        shaUrl = null;
        if (root == null || !root.ContainsKey("assets")) return;
        IList assets = root["assets"] as IList;
        if (assets == null) return;

        string zipUrl = null, zipName = null;
        long zipSize = 0L;
        string exeUrl = null, exeName = null;
        long exeSize = 0L;

        for (int i = 0; i < assets.Count; i++)
        {
            Dictionary<string, object> a = assets[i] as Dictionary<string, object>;
            if (a == null) continue;
            string name = a.ContainsKey("name") ? Convert.ToString(a["name"]) : "";
            string dl = a.ContainsKey("browser_download_url") ? Convert.ToString(a["browser_download_url"]) : "";
            if (!SecurityHelpers.IsSafeHttpsUrl(dl, "github.com", "githubusercontent.com")) continue;

            if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                shaUrl = dl;
                continue;
            }
            if (name.Equals("Metrolist.exe", StringComparison.OrdinalIgnoreCase))
            {
                assetUrl = dl;
                assetName = name;
                assetSizeBytes = ReadAssetSize(a);
                continue;
            }
            if (exeUrl == null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                name.IndexOf("Dev", StringComparison.OrdinalIgnoreCase) < 0)
            {
                exeUrl = dl;
                exeName = name;
                exeSize = ReadAssetSize(a);
            }
            if (zipUrl == null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                zipUrl = dl;
                zipName = name;
                zipSize = ReadAssetSize(a);
            }
        }
        if (assetUrl == null)
        {
            if (exeUrl != null) { assetUrl = exeUrl; assetName = exeName; assetSizeBytes = exeSize; }
            else { assetUrl = zipUrl; assetName = zipName; assetSizeBytes = zipSize; }
        }
    }

    public static void FetchLatestReleaseAsync(Action<AppUpdateReleaseInfo, string> onDone)
    {
        if (onDone == null) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> root = null;
                string baseApi = "https://api.github.com/repos/" + BuildInfo.GitHubRepo + "/releases";
                try
                {
                    string json = HttpGetJson(baseApi + "/latest");
                    root = js.DeserializeObject(json) as Dictionary<string, object>;
                }
                catch (WebException wex)
                {
                    if (ErrorText.GetHttpStatusCode(wex) != 404) throw;
                    string arrJson = HttpGetJson(baseApi + "?per_page=1");
                    IList list = js.DeserializeObject(arrJson) as IList;
                    if (list != null && list.Count > 0)
                        root = list[0] as Dictionary<string, object>;
                }

                if (root == null)
                {
                    AppUpdateReleaseInfo emptyInfo = new AppUpdateReleaseInfo();
                    emptyInfo.Tag = "v" + BuildInfo.AppVersion;
                    emptyInfo.VersionDisplay = BuildInfo.AppVersion;
                    emptyInfo.HtmlUrl = BuildInfo.ReleasesPageUrl;
                    emptyInfo.IsUpdateAvailable = false;
                    emptyInfo.CheckedAtUtc = DateTime.UtcNow;
                    onDone(emptyInfo, null);
                    return;
                }

                string tag = root.ContainsKey("tag_name") ? Convert.ToString(root["tag_name"]) : "";
                string relName = root.ContainsKey("name") ? Convert.ToString(root["name"]) : tag;
                string pub = root.ContainsKey("published_at") ? Convert.ToString(root["published_at"]) : "";
                string html = root.ContainsKey("html_url") ? Convert.ToString(root["html_url"]) : BuildInfo.ReleasesPageUrl;
                string body = root.ContainsKey("body") ? Convert.ToString(root["body"]) : "";
                string assetUrl, assetName, shaUrl;
                long assetSize;
                PickReleaseAsset(root, out assetUrl, out assetName, out assetSize, out shaUrl);

                if (pub.Length >= 10) pub = pub.Substring(0, 10);
                string remoteLabel = !string.IsNullOrEmpty(tag) ? tag : relName;
                int cmp = CompareVersionStrings(BuildInfo.AppVersion, remoteLabel);

                AppUpdateReleaseInfo info = new AppUpdateReleaseInfo();
                info.Tag = remoteLabel;
                info.VersionDisplay = StripLeadingV(remoteLabel);
                if (string.IsNullOrEmpty(info.VersionDisplay)) info.VersionDisplay = BuildInfo.AppVersion;
                info.ReleaseTitle = relName ?? "";
                info.PublishedDate = pub ?? "";
                info.Body = body ?? "";
                info.HtmlUrl = SecurityHelpers.IsSafeHttpsUrl(html, "github.com") ? html : BuildInfo.ReleasesPageUrl;
                info.AssetUrl = assetUrl ?? "";
                info.AssetName = assetName ?? "";
                info.AssetSizeBytes = assetSize;
                info.ChecksumUrl = shaUrl ?? "";
                info.IsUpdateAvailable = cmp < 0;
                info.CheckedAtUtc = DateTime.UtcNow;
                onDone(info, null);
            }
            catch (Exception ex)
            {
                onDone(null, ErrorText.Friendly(ex));
            }
        });
    }

    public static void DownloadAndInstallAsync(
        AppUpdateReleaseInfo info,
        Func<bool> isCancelled,
        Action<float, bool, string> onProgress,
        Action<bool, bool, string, string> onFinished)
    {
        if (info == null || string.IsNullOrEmpty(info.AssetUrl))
        {
            if (onFinished != null) onFinished(false, false, null, "No downloadable release asset found.");
            return;
        }

        string url = info.AssetUrl;
        string shaUrl = info.ChecksumUrl;
        string assetName = string.IsNullOrEmpty(info.AssetName) ? "Metrolist.exe" : info.AssetName;
        string tagVer = string.IsNullOrEmpty(info.Tag) ? "latest" : info.Tag;
        string curExe = Application.ExecutablePath;
        string exeDir = Path.GetDirectoryName(curExe);
        string tagSafe = tagVer.Replace("/", "-").Replace("\\", "-");

        ThreadPool.QueueUserWorkItem(delegate
        {
            string tempDl = Path.Combine(Path.GetTempPath(), "MetrolistUpdate_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part");
            string stagedExe = Path.Combine(Path.GetTempPath(), "MetrolistUpdate_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
            try
            {
                if (!SecurityHelpers.IsSafeHttpsUrl(url, "github.com", "githubusercontent.com"))
                    throw new InvalidDataException("Refused untrusted update download URL.");
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 30000;
                req.UserAgent = "Metrolist-Desktop/" + BuildInfo.AppVersion;

                long totalBytes = -1;
                long readBytes = 0;
                int lastUiTick = 0;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    totalBytes = resp.ContentLength;
                    using (Stream inStream = resp.GetResponseStream())
                    using (FileStream outStream = new FileStream(tempDl, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = inStream.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (isCancelled != null && isCancelled())
                            {
                                try { req.Abort(); } catch { }
                                throw new OperationCanceledException();
                            }
                            outStream.Write(buf, 0, n);
                            readBytes += n;
                            int now = Environment.TickCount;
                            if (onProgress != null && unchecked(now - lastUiTick) >= 45)
                            {
                                lastUiTick = now;
                                float frac = totalBytes > 0 ? Math.Min(1f, (float)readBytes / totalBytes) : 0.35f;
                                string msg = totalBytes > 0
                                    ? string.Format(CultureInfo.InvariantCulture, "Downloading update ({0:0.0} / {1:0.0} MB)", readBytes / 1048576.0, totalBytes / 1048576.0)
                                    : string.Format(CultureInfo.InvariantCulture, "Downloading update ({0:0.0} MB)", readBytes / 1048576.0);
                                onProgress(frac, false, msg);
                            }
                        }
                    }
                }

                if (onProgress != null)
                    onProgress(1f, true, "Verifying checksum and applying update...");

                string sumsText = null;
                if (!string.IsNullOrEmpty(shaUrl) && SecurityHelpers.IsSafeHttpsUrl(shaUrl, "github.com", "githubusercontent.com"))
                {
                    try { sumsText = Util.HttpGetText(shaUrl, "*/*", 12000); }
                    catch { sumsText = null; }
                }

                if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrEmpty(sumsText))
                    {
                        string expectedZip = ParseExpectedSha256(sumsText, assetName);
                        if (!string.IsNullOrEmpty(expectedZip))
                        {
                            string actualZip = ComputeFileSha256Hex(tempDl);
                            if (!string.Equals(actualZip, expectedZip, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("Update archive checksum mismatch (SHA-256).");
                        }
                    }
                    bool foundExe = false;
                    using (ZipArchive za = ZipFile.OpenRead(tempDl))
                    {
                        foreach (ZipArchiveEntry entry in za.Entries)
                        {
                            string en = Path.GetFileName(entry.FullName);
                            if (en.Equals("Metrolist.exe", StringComparison.OrdinalIgnoreCase) ||
                                (!foundExe && en.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && en.IndexOf("Dev", StringComparison.OrdinalIgnoreCase) < 0))
                            {
                                entry.ExtractToFile(stagedExe, true);
                                foundExe = true;
                                if (en.Equals("Metrolist.exe", StringComparison.OrdinalIgnoreCase)) break;
                            }
                        }
                    }
                    try { if (File.Exists(tempDl)) File.Delete(tempDl); } catch { }
                    if (!foundExe) throw new InvalidDataException("Release archive does not contain Metrolist.exe.");
                }
                else
                {
                    if (File.Exists(stagedExe)) File.Delete(stagedExe);
                    File.Move(tempDl, stagedExe);
                }

                if (!string.IsNullOrEmpty(sumsText))
                {
                    string wantExeName = assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? "Metrolist.exe" : assetName;
                    string expectedExe = ParseExpectedSha256(sumsText, wantExeName);
                    if (!string.IsNullOrEmpty(expectedExe))
                    {
                        string actualExe = ComputeFileSha256Hex(stagedExe);
                        if (!string.Equals(actualExe, expectedExe, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Update binary checksum mismatch (SHA-256).");
                    }
                }

                if (!VerifyDownloadedExeFile(stagedExe))
                    throw new InvalidDataException("Downloaded update failed executable verification.");

                string oldExe = curExe + ".old";
                bool installedInPlace = false;
                string fallbackSaved = null;
                try
                {
                    string targetNew = Path.Combine(exeDir, Path.GetFileName(curExe) + ".new");
                    if (File.Exists(targetNew)) File.Delete(targetNew);
                    File.Copy(stagedExe, targetNew, true);
                    if (File.Exists(oldExe)) File.Delete(oldExe);
                    File.Move(curExe, oldExe);
                    File.Move(targetNew, curExe);
                    installedInPlace = true;
                }
                catch
                {
                    string dlDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                    if (!Directory.Exists(dlDir)) Directory.CreateDirectory(dlDir);
                    fallbackSaved = Path.Combine(dlDir, "Metrolist-" + tagSafe + ".exe");
                    File.Copy(stagedExe, fallbackSaved, true);
                }
                finally
                {
                    try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch { }
                }

                if (installedInPlace)
                {
                    SavePendingWhatsNew(info);
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(curExe, "--updated");
                        psi.UseShellExecute = false;
                        psi.WorkingDirectory = exeDir;
                        Process.Start(psi);
                    }
                    catch { }
                }
                if (onFinished != null) onFinished(installedInPlace, false, fallbackSaved, null);
            }
            catch (OperationCanceledException)
            {
                try { if (File.Exists(tempDl)) File.Delete(tempDl); } catch { }
                try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch { }
                if (onFinished != null) onFinished(false, true, null, null);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tempDl)) File.Delete(tempDl); } catch { }
                try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch { }
                if (onFinished != null) onFinished(false, false, null, ErrorText.Friendly(ex));
            }
        });
    }

    public static string PendingWhatsNewPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            BuildInfo.AppDataFolderName,
            "pending_whatsnew.txt");
    }

    public static string FormatPendingWhatsNew(string versionDisplay, string body)
    {
        string ver = StripLeadingV(versionDisplay);
        if (string.IsNullOrEmpty(ver)) ver = BuildInfo.AppVersion;
        ver = ver.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return ver + "\n" + (body ?? "").Replace("\r\n", "\n");
    }

    public static bool ParsePendingWhatsNew(string raw, out string versionDisplay, out string body)
    {
        versionDisplay = "";
        body = "";
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string norm = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        int nl = norm.IndexOf('\n');
        if (nl < 0)
        {
            versionDisplay = StripLeadingV(norm);
            body = "";
        }
        else
        {
            versionDisplay = StripLeadingV(norm.Substring(0, nl));
            body = norm.Substring(nl + 1).Trim();
        }
        return !string.IsNullOrEmpty(versionDisplay);
    }

    public static void SavePendingWhatsNew(AppUpdateReleaseInfo info)
    {
        if (info == null) return;
        try
        {
            string path = PendingWhatsNewPath();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string payload = FormatPendingWhatsNew(info.VersionDisplay, info.Body);
            File.WriteAllText(path, payload, new UTF8Encoding(false));
        }
        catch { }
    }

    public static bool TryConsumePendingWhatsNew(out string versionDisplay, out string body)
    {
        versionDisplay = "";
        body = "";
        try
        {
            string path = PendingWhatsNewPath();
            if (!File.Exists(path)) return false;
            string raw = File.ReadAllText(path, Encoding.UTF8);
            try { File.Delete(path); } catch { }
            return ParsePendingWhatsNew(raw, out versionDisplay, out body);
        }
        catch
        {
            return false;
        }
    }
}
