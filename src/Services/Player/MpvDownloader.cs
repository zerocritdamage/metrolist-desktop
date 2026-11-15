using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static class MpvDownloader
{
    private const string ReleaseApiUrl = "https://api.github.com/repos/shinchiro/mpv-winbuild-cmake/releases/latest";
    private const string SevenZipUrl = "https://www.7-zip.org/a/7zr.exe";

    public static void DownloadAsync(Action<string, int> onProgress, Action<bool, string> onComplete)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "Metrolist_mpv_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                string szExe = Path.Combine(tempDir, "7zr.exe");

                if (onProgress != null) onProgress("Downloading extractor tool...", 5);
                using (var wc = new WebClient())
                {
                    wc.Headers["User-Agent"] = "Metrolist/1.0";
                    wc.DownloadFile(SevenZipUrl, szExe);
                }

                if (onProgress != null) onProgress("Checking latest mpv release...", 15);
                string releaseJson = "";
                var req = (HttpWebRequest)WebRequest.Create(ReleaseApiUrl);
                req.UserAgent = "Metrolist/1.0";
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                {
                    releaseJson = sr.ReadToEnd();
                }

                // Look for mpv-dev-x86_64-*.7z (avoid v3)
                // "browser_download_url": "https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/.../mpv-dev-x86_64-20240407-git-....7z"
                var matches = Regex.Matches(releaseJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]+mpv-dev-x86_64-(?!v3)[^\"]+\\.7z)\"");
                if (matches.Count == 0)
                {
                    // Fallback search for any mpv-dev-x86_64 7z
                    matches = Regex.Matches(releaseJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]+mpv-dev-x86_64-[^\"]+\\.7z)\"");
                }

                if (matches.Count == 0)
                {
                    if (onComplete != null) onComplete(false, "Could not find mpv-dev-x86_64 download package in GitHub release.");
                    return;
                }

                string downloadUrl = matches[0].Groups[1].Value;
                string archivePath = Path.Combine(tempDir, "mpv-dev.7z");

                if (onProgress != null) onProgress("Downloading mpv package (~30 MB)...", 20);
                using (var wc = new WebClient())
                {
                    wc.Headers["User-Agent"] = "Metrolist/1.0";
                    wc.DownloadProgressChanged += delegate(object s, DownloadProgressChangedEventArgs e)
                    {
                        if (onProgress != null)
                        {
                            int pct = 20 + (int)(e.ProgressPercentage * 0.65); // 20% to 85%
                            onProgress(string.Format("Downloading mpv package ({0} MB / {1} MB)...",
                                (e.BytesReceived / 1048576.0).ToString("0.0"),
                                (e.TotalBytesToReceive / 1048576.0).ToString("0.0")), pct);
                        }
                    };
                    var sync = new ManualResetEvent(false);
                    Exception dlErr = null;
                    wc.DownloadFileCompleted += delegate(object s, System.ComponentModel.AsyncCompletedEventArgs e)
                    {
                        dlErr = e.Error;
                        sync.Set();
                    };
                    wc.DownloadFileAsync(new Uri(downloadUrl), archivePath);
                    sync.WaitOne();
                    if (dlErr != null) throw dlErr;
                }

                if (onProgress != null) onProgress("Extracting mpv-2.dll...", 90);
                string extractDir = Path.Combine(tempDir, "extracted");
                Directory.CreateDirectory(extractDir);

                var psi = new ProcessStartInfo
                {
                    FileName = szExe,
                    Arguments = string.Format("e \"{0}\" libmpv-2.dll mpv-2.dll -o\"{1}\" -r -y", archivePath, extractDir),
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit();
                }

                // Check extracted file
                string extractedFile = Path.Combine(extractDir, "libmpv-2.dll");
                if (!File.Exists(extractedFile)) extractedFile = Path.Combine(extractDir, "mpv-2.dll");

                if (!File.Exists(extractedFile))
                {
                    // Recursively check
                    var found = Directory.GetFiles(extractDir, "*mpv*.dll", SearchOption.AllDirectories);
                    if (found.Length > 0) extractedFile = found[0];
                }

                if (!File.Exists(extractedFile))
                {
                    if (onComplete != null) onComplete(false, "Extracted archive did not contain libmpv-2.dll or mpv-2.dll.");
                    return;
                }

                string targetDll = Path.Combine(MainForm.AppDir(), "mpv-2.dll");
                File.Copy(extractedFile, targetDll, true);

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

