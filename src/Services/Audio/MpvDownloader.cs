using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

static class MpvDownloader
{
    private const long MinMpvDllBytes = 1048576L;

    internal static bool TryExtractFromZip(string zipPath, string extractDir, out string extractedDllPath, out string err)
    {
        extractedDllPath = null;
        err = "";
        try
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
            {
                err = "Downloaded mpv archive is missing.";
                return false;
            }
            Directory.CreateDirectory(extractDir);
            string destPath = Path.Combine(extractDir, "mpv-2.dll");
            using (ZipArchive za = ZipFile.OpenRead(zipPath))
            {
                ZipArchiveEntry best = null;
                for (int i = 0; i < za.Entries.Count; i++)
                {
                    ZipArchiveEntry entry = za.Entries[i];
                    string name = entry.Name ?? "";
                    if (name.Length == 0) continue;
                    if (name.Equals("mpv-2.dll", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("libmpv-2.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        best = entry;
                        break;
                    }
                    if (best == null &&
                        name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                        name.IndexOf("mpv", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        best = entry;
                    }
                }
                if (best == null)
                {
                    err = "Downloaded zip archive did not contain mpv-2.dll.";
                    return false;
                }
                using (Stream inStream = best.Open())
                using (FileStream outStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[65536];
                    int n;
                    while ((n = inStream.Read(buf, 0, buf.Length)) > 0)
                        outStream.Write(buf, 0, n);
                }
            }
            if (!SecurityHelpers.IsValidPeFile(destPath, MinMpvDllBytes))
            {
                try { File.Delete(destPath); } catch { }
                err = "Extracted mpv-2.dll failed PE binary verification.";
                return false;
            }
            extractedDllPath = destPath;
            return true;
        }
        catch (Exception ex)
        {
            err = "Failed to extract mpv zip archive: " + ex.Message;
            return false;
        }
    }

    static bool TryExtractReleaseZipAsset(Dictionary<string, object> root, out string zipUrl, out string zipName, out string shaUrl)
    {
        zipUrl = null;
        zipName = null;
        shaUrl = null;
        if (root == null || !root.ContainsKey("assets")) return false;
        IList assets = root["assets"] as IList;
        if (assets == null) return false;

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
            if (name.Equals("mpv-2-win-x64.zip", StringComparison.OrdinalIgnoreCase))
            {
                zipUrl = dl;
                zipName = name;
            }
            else if (zipUrl == null &&
                name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                name.IndexOf("mpv", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                zipUrl = dl;
                zipName = name;
            }
        }
        return !string.IsNullOrEmpty(zipUrl);
    }

    static bool TryFetchPrimaryZipAsset(out string zipUrl, out string zipName, out string shaUrl)
    {
        zipUrl = null;
        zipName = null;
        shaUrl = null;
        try
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            string baseApi = "https://api.github.com/repos/" + BuildInfo.GitHubRepo + "/releases";
            try
            {
                string json = Util.HttpGetText(baseApi + "/latest", "application/vnd.github+json", 10000);
                Dictionary<string, object> latest = js.DeserializeObject(json) as Dictionary<string, object>;
                if (TryExtractReleaseZipAsset(latest, out zipUrl, out zipName, out shaUrl))
                    return true;
            }
            catch (WebException wex)
            {
                if (ErrorText.GetHttpStatusCode(wex) != 404) return false;
            }

            string arrJson = Util.HttpGetText(baseApi + "?per_page=10", "application/vnd.github+json", 10000);
            IList list = js.DeserializeObject(arrJson) as IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    Dictionary<string, object> rel = list[i] as Dictionary<string, object>;
                    if (TryExtractReleaseZipAsset(rel, out zipUrl, out zipName, out shaUrl))
                        return true;
                }
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    static void DownloadFileWithProgress(string url, string destPath, Action<string, int> onProgress)
    {
        using (var wc = new WebClient())
        {
            wc.Headers["User-Agent"] = "Metrolist-Desktop/" + BuildInfo.AppVersion;
            wc.DownloadProgressChanged += delegate(object s, DownloadProgressChangedEventArgs e)
            {
                if (onProgress != null)
                {
                    int pct = 20 + (int)(e.ProgressPercentage * 0.65);
                    if (e.TotalBytesToReceive > 0)
                    {
                        onProgress(string.Format("Downloading mpv package ({0} MB / {1} MB)...",
                            (e.BytesReceived / 1048576.0).ToString("0.0"),
                            (e.TotalBytesToReceive / 1048576.0).ToString("0.0")), pct);
                    }
                    else
                    {
                        onProgress(string.Format("Downloading mpv package ({0} MB)...",
                            (e.BytesReceived / 1048576.0).ToString("0.0")), pct);
                    }
                }
            };
            var sync = new ManualResetEvent(false);
            Exception dlErr = null;
            wc.DownloadFileCompleted += delegate(object s, System.ComponentModel.AsyncCompletedEventArgs e)
            {
                dlErr = e.Error;
                sync.Set();
            };
            wc.DownloadFileAsync(new Uri(url), destPath);
            sync.WaitOne();
            if (dlErr != null) throw dlErr;
        }
    }

    public static void DownloadAsync(Action<string, int> onProgress, Action<bool, string> onComplete, bool dryRun)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "Metrolist_mpv_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }

                if (onProgress != null) onProgress("Checking latest mpv release...", 10);
                string extractDir = Path.Combine(tempDir, "extracted");
                Directory.CreateDirectory(extractDir);
                string fullExtracted = null;

                string primaryZipUrl, primaryZipName, primaryShaUrl;
                if (!TryFetchPrimaryZipAsset(out primaryZipUrl, out primaryZipName, out primaryShaUrl))
                {
                    if (onComplete != null)
                        onComplete(false, "Could not find mpv-2-win-x64.zip on GitHub Releases. Download mpv-2.dll manually and place it in %APPDATA%\\Metrolist\\.");
                    return;
                }

                string zipPath = Path.Combine(tempDir, "mpv-2-win-x64.zip");
                if (onProgress != null) onProgress("Downloading mpv runtime (.zip)...", 20);
                DownloadFileWithProgress(primaryZipUrl, zipPath, onProgress);

                if (!string.IsNullOrEmpty(primaryShaUrl) && SecurityHelpers.IsSafeHttpsUrl(primaryShaUrl, "github.com", "githubusercontent.com"))
                {
                    if (onProgress != null) onProgress("Verifying SHA-256 checksum...", 87);
                    string sumsText = Util.HttpGetText(primaryShaUrl, "text/plain", 10000);
                    string expected = UpdatesDialog.ParseExpectedSha256(sumsText, primaryZipName);
                    if (!string.IsNullOrEmpty(expected))
                    {
                        string actual = UpdatesDialog.ComputeFileSha256Hex(zipPath);
                        if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                        {
                            if (onComplete != null) onComplete(false, "Downloaded mpv runtime checksum verification failed.");
                            return;
                        }
                    }
                }

                if (onProgress != null) onProgress("Extracting mpv-2.dll...", 90);
                string zipErr;
                if (!TryExtractFromZip(zipPath, extractDir, out fullExtracted, out zipErr))
                {
                    if (onComplete != null) onComplete(false, zipErr);
                    return;
                }

                if (dryRun)
                {
                    if (onProgress != null) onProgress("Verified mpv-2.dll (dry run)", 100);
                    if (onComplete != null) onComplete(true, null);
                    return;
                }

                string targetDll = Path.Combine(AppWindow.SharedRuntimeDir(), "mpv-2.dll");
                File.Copy(fullExtracted, targetDll, true);

                if (onProgress != null) onProgress("Complete!", 100);
                if (onComplete != null) onComplete(true, null);
            }
            catch (Exception ex)
            {
                if (onComplete != null) onComplete(false, ex.Message);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        });
    }
}
