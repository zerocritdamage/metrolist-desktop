using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;

// Stream URL resolution, player client fallbacks, and audio download logic for YouTubeService
public static partial class YouTubeService
{
    public static StreamFormatInfo ResolveAudioStream(string videoId, Func<bool> shouldCancel)
    {
        return ResolveAudioStream(videoId, shouldCancel, 0, false);
    }

    public static StreamFormatInfo ResolveAudioStream(string videoId, Func<bool> shouldCancel, int startClientIndex, bool forceRefreshVisitorData)
    {
        return ResolveAudioStream(videoId, shouldCancel, startClientIndex, forceRefreshVisitorData, -1);
    }

    // qualityMode: -1=streaming best any, 0=Best M4A (highest audio/mp4), 1=Data Saver M4A (lowest audio/mp4), 2=Best Opus (highest audio/webm)
    public static StreamFormatInfo ResolveAudioStream(string videoId, Func<bool> shouldCancel, int startClientIndex, bool forceRefreshVisitorData, int qualityMode)
    {
        if (string.IsNullOrEmpty(videoId)) return null;
        if (shouldCancel != null && shouldCancel()) return null;

        int normStart = ((startClientIndex % 3) + 3) % 3;
        for (int step = 0; step < 3; step++)
        {
            if (shouldCancel != null && shouldCancel()) return null;
            int clientIdx = (normStart + step) % 3;
            bool refreshSession = forceRefreshVisitorData || step > 0;
            StreamFormatInfo info = null;
            if (clientIdx == 0)
            {
                info = QueryStreamWithAndroidVrInfo(videoId, !refreshSession, qualityMode);
            }
            else if (clientIdx == 1)
            {
                string visitorData = GetVisitorData(refreshSession);
                if (shouldCancel != null && shouldCancel()) return null;
                info = QueryStreamWithVisionOsInfo(videoId, visitorData, !refreshSession, qualityMode);
            }
            else
            {
                string visitorData = GetVisitorData(refreshSession);
                if (shouldCancel != null && shouldCancel()) return null;
                info = QueryStreamWithIosInfo(videoId, visitorData, !refreshSession, qualityMode);
            }
            if (shouldCancel != null && shouldCancel()) return null;
            if (info != null && !string.IsNullOrEmpty(info.Url)) return info;
        }
        return null;
    }

    private static string FindExistingAudioFile(string targetDir, string videoId)
    {
        string[] exts = new string[] { ".m4a", ".webm", ".opus", ".mp3", ".mp4", ".aac" };
        for (int i = 0; i < exts.Length; i++)
        {
            string candidate = Path.Combine(targetDir, videoId + exts[i]);
            if (!File.Exists(candidate)) continue;
            try
            {
                FileInfo fi = new FileInfo(candidate);
                if (fi.Length > 0) return candidate;
                File.Delete(candidate);
            }
            catch { }
        }
        return null;
    }

    private static void CleanupStalePartFiles(string targetDir, string videoId)
    {
        try
        {
            DateTime cutoff = DateTime.UtcNow.AddMinutes(-5);
            string[] files = Directory.GetFiles(targetDir, videoId + ".*.part");
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(files[i]) < cutoff)
                        File.Delete(files[i]);
                }
                catch { }
            }
        }
        catch { }
    }

    private static bool SleepInterruptible(int totalMs, Func<bool> shouldCancel)
    {
        int remaining = totalMs;
        while (remaining > 0)
        {
            if (shouldCancel != null && shouldCancel()) return false;
            int step = remaining > 100 ? 100 : remaining;
            Thread.Sleep(step);
            remaining -= step;
        }
        return shouldCancel == null || !shouldCancel();
    }

    public static bool DownloadAudio(string videoId, string targetDir, string preferredBaseName, int qualityMode, int preferredClientIndex, bool forceRefreshSession, Func<bool> shouldCancel, Action<long, long> onProgress, out string finalPath, out string error, out bool retryable)
    {
        finalPath = null;
        error = null;
        retryable = false;

        try
        {
            if (string.IsNullOrEmpty(videoId)) { error = "Invalid video id"; return false; }
            if (shouldCancel != null && shouldCancel()) { error = "Download cancelled."; return false; }
            Directory.CreateDirectory(targetDir);

            bool hasCustomName = !string.IsNullOrEmpty(preferredBaseName);
            if (!hasCustomName)
            {
                string existing = FindExistingAudioFile(targetDir, videoId);
                if (!string.IsNullOrEmpty(existing))
                {
                    finalPath = existing;
                    return true;
                }
            }
            CleanupStalePartFiles(targetDir, videoId);

            const int maxAttempts = 3;
            bool refreshSession = forceRefreshSession;
            string partTag = Guid.NewGuid().ToString("N").Substring(0, 8);

            for (int attempt = 1; ; attempt++)
            {
                if (shouldCancel != null && shouldCancel()) { error = "Download cancelled."; return false; }

                int startClient = preferredClientIndex == 0 ? 1 : preferredClientIndex;
                int clientIdx = (((startClient % 3) + 3) + (attempt - 1)) % 3;
                StreamFormatInfo info = ResolveAudioStream(videoId, shouldCancel, clientIdx, refreshSession, qualityMode);
                if (shouldCancel != null && shouldCancel()) { error = "Download cancelled."; return false; }

                if (info == null || string.IsNullOrEmpty(info.Url))
                {
                    InvalidateVisitorData();
                    refreshSession = true;
                    retryable = true;
                    if (attempt >= maxAttempts)
                    {
                        error = "Could not resolve audio stream URL.";
                        return false;
                    }
                    if (!SleepInterruptible(700 * attempt, shouldCancel))
                    {
                        error = "Download cancelled.";
                        retryable = false;
                        return false;
                    }
                    continue;
                }

                string mime = info.MimeType ?? "";
                bool isWebm = mime.IndexOf("webm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              info.Url.IndexOf("mime=audio%2Fwebm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              info.Url.IndexOf("mime=audio/webm", StringComparison.OrdinalIgnoreCase) >= 0;
                string ext = isWebm ? ".webm" : ".m4a";
                string baseName = hasCustomName ? preferredBaseName : videoId;
                string targetFile = Path.Combine(targetDir, baseName + ext);
                if (hasCustomName && File.Exists(targetFile))
                    targetFile = Path.Combine(targetDir, baseName + " (" + videoId + ")" + ext);
                string partFile = Path.Combine(targetDir, videoId + "." + partTag + ".part");

                try
                {
                    string ua = !string.IsNullOrEmpty(info.UserAgent) ? info.UserAgent : VisionOsUserAgent;
                    long expectedLen = info.ContentLength > 0 ? info.ContentLength : -1;
                    long totalBytes = 0;
                    int lastReportTick = Environment.TickCount;
                    byte[] buffer = new byte[65536];
                    bool useRanged = expectedLen > 0 && info.Url.IndexOf("range=", StringComparison.OrdinalIgnoreCase) < 0;

                    if (useRanged)
                    {
                        const long chunkSize = 2L * 1024L * 1024L;
                        if (onProgress != null)
                            try { onProgress(0, expectedLen); } catch { }
                        using (FileStream outStream = new FileStream(partFile, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            long off = 0;
                            string sep = info.Url.IndexOf('?') >= 0 ? "&range=" : "?range=";
                            while (off < expectedLen)
                            {
                                if (shouldCancel != null && shouldCancel())
                                {
                                    error = "Download cancelled.";
                                    retryable = false;
                                    try { outStream.Close(); } catch { }
                                    try { if (File.Exists(partFile)) File.Delete(partFile); } catch { }
                                    return false;
                                }
                                long end = Math.Min(expectedLen - 1, off + chunkSize - 1);
                                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.Url + sep + off + "-" + end);
                                req.UserAgent = ua;
                                req.Timeout = 20000;
                                req.ReadWriteTimeout = 25000;
                                req.KeepAlive = true;
                                long chunkRead = 0;
                                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                                using (Stream inStream = resp.GetResponseStream())
                                {
                                    int bytesRead;
                                    while ((bytesRead = inStream.Read(buffer, 0, buffer.Length)) > 0)
                                    {
                                        if (shouldCancel != null && shouldCancel())
                                        {
                                            try { req.Abort(); } catch { }
                                            error = "Download cancelled.";
                                            retryable = false;
                                            try { outStream.Close(); } catch { }
                                            try { if (File.Exists(partFile)) File.Delete(partFile); } catch { }
                                            return false;
                                        }
                                        outStream.Write(buffer, 0, bytesRead);
                                        chunkRead += bytesRead;
                                        totalBytes += bytesRead;
                                        if (onProgress != null)
                                        {
                                            int nowTick = Environment.TickCount;
                                            if (unchecked(nowTick - lastReportTick) >= 120)
                                            {
                                                lastReportTick = nowTick;
                                                try { onProgress(totalBytes, expectedLen); } catch { }
                                            }
                                        }
                                    }
                                }
                                if (chunkRead <= 0)
                                    throw new IOException("Empty ranged audio chunk at offset " + off + ".");
                                off += chunkRead;
                            }
                        }
                    }
                    else
                    {
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.Url);
                        req.UserAgent = ua;
                        req.Timeout = 25000;
                        req.ReadWriteTimeout = 30000;
                        req.KeepAlive = (attempt == 1 && !refreshSession);

                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        {
                            expectedLen = resp.ContentLength > 0 ? resp.ContentLength : info.ContentLength;
                            if (onProgress != null && expectedLen > 0)
                                try { onProgress(0, expectedLen); } catch { }
                            using (Stream inStream = resp.GetResponseStream())
                            using (FileStream outStream = new FileStream(partFile, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                int bytesRead;
                                while ((bytesRead = inStream.Read(buffer, 0, buffer.Length)) > 0)
                                {
                                    if (shouldCancel != null && shouldCancel())
                                    {
                                        try { req.Abort(); } catch { }
                                        error = "Download cancelled.";
                                        retryable = false;
                                        try { outStream.Close(); } catch { }
                                        try { if (File.Exists(partFile)) File.Delete(partFile); } catch { }
                                        return false;
                                    }
                                    outStream.Write(buffer, 0, bytesRead);
                                    totalBytes += bytesRead;
                                    if (onProgress != null)
                                    {
                                        int nowTick = Environment.TickCount;
                                        if (unchecked(nowTick - lastReportTick) >= 120)
                                        {
                                            lastReportTick = nowTick;
                                            try { onProgress(totalBytes, expectedLen); } catch { }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    if (totalBytes <= 0 || (expectedLen > 0 && totalBytes < expectedLen))
                        throw new IOException("Incomplete audio stream (" + totalBytes + " bytes).");

                    if (onProgress != null)
                        try { onProgress(totalBytes, expectedLen > 0 ? expectedLen : totalBytes); } catch { }

                    try { if (File.Exists(targetFile)) File.Delete(targetFile); } catch { }
                    try { File.Move(partFile, targetFile); }
                    catch
                    {
                        File.Copy(partFile, targetFile, true);
                        try { if (File.Exists(partFile)) File.Delete(partFile); } catch { }
                    }

                    FileInfo finalInfo = new FileInfo(targetFile);
                    if (!finalInfo.Exists || finalInfo.Length <= 0)
                    {
                        try { if (finalInfo.Exists) finalInfo.Delete(); } catch { }
                        throw new IOException("Empty audio file.");
                    }

                    finalPath = targetFile;
                    retryable = false;
                    return true;
                }
                catch (Exception dex)
                {
                    try { if (File.Exists(partFile)) File.Delete(partFile); } catch { }
                    if (shouldCancel != null && shouldCancel())
                    {
                        error = "Download cancelled.";
                        retryable = false;
                        return false;
                    }

                    bool shouldRefreshClient;
                    bool canRetry = ErrorText.IsRetryableDownloadError(dex, out shouldRefreshClient);
                    retryable = canRetry;
                    if (shouldRefreshClient)
                    {
                        InvalidateVisitorData();
                        refreshSession = true;
                    }
                    if (!canRetry || attempt >= maxAttempts)
                    {
                        error = ErrorText.Friendly(dex);
                        return false;
                    }

                    int code = ErrorText.GetHttpStatusCode(dex);
                    int delayMs = (code == 429 ? 2000 : 800) * attempt;
                    if (!SleepInterruptible(delayMs, shouldCancel))
                    {
                        error = "Download cancelled.";
                        retryable = false;
                        return false;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            error = ErrorText.Friendly(ex);
            bool dummy;
            retryable = ErrorText.IsRetryableDownloadError(ex, out dummy);
            return false;
        }
    }

    private static StreamFormatInfo QueryPlayerClient(string videoId, string clientName, string clientIdHeader, string clientVersion, string userAgent, string profileName, Dictionary<string, object> clientContext, string visitorData, bool keepAlive, int qualityMode)
    {
        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/youtubei/v1/player?prettyPrint=false");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.UserAgent = userAgent;
            req.Referer = "https://music.youtube.com/";
            req.Headers["Origin"] = "https://music.youtube.com";
            req.Headers["X-YouTube-Client-Name"] = clientIdHeader;
            req.Headers["X-YouTube-Client-Version"] = clientVersion;
            req.Headers["X-Goog-Api-Format-Version"] = "1";
            req.Headers["Accept-Language"] = "en-US,en;q=0.9";
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            req.KeepAlive = keepAlive;

            if (!string.IsNullOrEmpty(visitorData))
                req.Headers["X-Goog-Visitor-Id"] = visitorData;

            Dictionary<string, object> context = new Dictionary<string, object>();
            context["client"] = clientContext;

            Dictionary<string, object> body = new Dictionary<string, object>();
            body["videoId"] = videoId;
            body["contentCheckOk"] = true;
            body["racyCheckOk"] = true;
            body["context"] = context;

            string jsonStr = Util.NewJson().Serialize(body);
            byte[] bytes = Encoding.UTF8.GetBytes(jsonStr);
            req.ContentLength = bytes.Length;

            using (Stream stream = req.GetRequestStream())
            {
                stream.Write(bytes, 0, bytes.Length);
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string respText = reader.ReadToEnd();
                return ExtractBestAudioInfoCore(respText, clientName, profileName, userAgent, qualityMode);
            }
        }
        catch
        {
            return null;
        }
    }

    private static StreamFormatInfo QueryStreamWithVisionOsInfo(string videoId, string visitorData, bool keepAlive, int qualityMode)
    {
        Dictionary<string, object> cc = new Dictionary<string, object>();
        cc["clientName"] = "VISIONOS";
        cc["clientVersion"] = "0.1";
        cc["osName"] = "VISION_OS";
        cc["osVersion"] = "1.3";
        cc["deviceMake"] = "Apple";
        cc["deviceModel"] = "RealityDevice14,1";
        cc["platform"] = "MOBILE";
        cc["hl"] = "en";
        cc["gl"] = MetrolistBrowse.UserCountryCode();
        if (!string.IsNullOrEmpty(visitorData)) cc["visitorData"] = visitorData;
        return QueryPlayerClient(videoId, "VISIONOS", "101", "0.1", VisionOsUserAgent, "iOS / Apple TV", cc, visitorData, keepAlive, qualityMode);
    }

    private static StreamFormatInfo QueryStreamWithAndroidVrInfo(string videoId, bool keepAlive, int qualityMode)
    {
        Dictionary<string, object> cc = new Dictionary<string, object>();
        cc["clientName"] = "ANDROID_VR";
        cc["clientVersion"] = "1.65.10";
        cc["osName"] = "Android";
        cc["osVersion"] = "12L";
        cc["deviceMake"] = "Oculus";
        cc["deviceModel"] = "Quest 3";
        cc["androidSdkVersion"] = "32";
        cc["hl"] = "en";
        cc["gl"] = MetrolistBrowse.UserCountryCode();
        return QueryPlayerClient(videoId, "ANDROID_VR", "28", "1.65.10", AndroidVrUserAgent, "Android VR 1.65.10", cc, null, keepAlive, qualityMode);
    }

    private static StreamFormatInfo QueryStreamWithIosInfo(string videoId, string visitorData, bool keepAlive, int qualityMode)
    {
        Dictionary<string, object> cc = new Dictionary<string, object>();
        cc["clientName"] = "IOS";
        cc["clientVersion"] = "20.10.4";
        cc["deviceMake"] = "Apple";
        cc["deviceModel"] = "iPhone16,2";
        cc["osName"] = "iPhone";
        cc["osVersion"] = "18.3.2.22D82";
        cc["platform"] = "MOBILE";
        cc["hl"] = "en";
        cc["gl"] = MetrolistBrowse.UserCountryCode();
        if (!string.IsNullOrEmpty(visitorData)) cc["visitorData"] = visitorData;
        return QueryPlayerClient(videoId, "IOS", "5", "20.10.4", IosUserAgent, "iOS 20.10.4", cc, visitorData, keepAlive, qualityMode);
    }

    private static StreamFormatInfo ExtractBestAudioInfo(string responseJson, string clientName, string profileName, string userAgent)
    {
        return ExtractBestAudioInfoCore(responseJson, clientName, profileName, userAgent, -1);
    }

    private static StreamFormatInfo ExtractBestAudioInfoCore(string responseJson, string clientName, string profileName, string userAgent, int qualityMode)
    {
        try
        {
            Dictionary<string, object> root = Util.NewJson().Deserialize<Dictionary<string, object>>(responseJson);
            if (root == null || !root.ContainsKey("streamingData")) return null;

            string vdAuthor = "";
            string vdChannelId = "";
            int vdDurSec = 0;
            Dictionary<string, object> vd = GetDict(root, "videoDetails");
            if (vd != null)
            {
                if (vd.ContainsKey("author")) vdAuthor = vd["author"] as string ?? "";
                if (vd.ContainsKey("channelId")) vdChannelId = vd["channelId"] as string ?? "";
                if (vd.ContainsKey("lengthSeconds"))
                    int.TryParse(Convert.ToString(vd["lengthSeconds"], CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out vdDurSec);
            }

            double? loudnessDb = null;
            Dictionary<string, object> playerConfig = GetDict(root, "playerConfig");
            Dictionary<string, object> audioConfig = GetDict(playerConfig, "audioConfig");
            if (audioConfig != null && audioConfig.ContainsKey("loudnessDb"))
            {
                try { loudnessDb = Convert.ToDouble(audioConfig["loudnessDb"], CultureInfo.InvariantCulture); }
                catch { }
            }

            Dictionary<string, object> streamingData = GetDict(root, "streamingData");
            if (streamingData == null || !streamingData.ContainsKey("adaptiveFormats")) return null;

            ArrayList formatsList = GetList(streamingData, "adaptiveFormats");
            if (formatsList == null) return null;

            StreamFormatInfo bestAny = null;
            int highestAny = 0;
            StreamFormatInfo bestM4a = null;
            int highestM4a = 0;
            StreamFormatInfo lowM4a = null;
            int lowestM4a = int.MaxValue;
            StreamFormatInfo bestWebm = null;
            int highestWebm = 0;

            foreach (object item in formatsList)
            {
                Dictionary<string, object> dict = item as Dictionary<string, object>;
                if (dict == null) continue;

                string mime = dict.ContainsKey("mimeType") ? dict["mimeType"] as string : "";
                if (!mime.StartsWith("audio/")) continue;

                int bitrate = dict.ContainsKey("bitrate") ? Convert.ToInt32(dict["bitrate"]) : 0;
                string url = dict.ContainsKey("url") ? dict["url"] as string : null;
                if (string.IsNullOrEmpty(url) || bitrate <= 0) continue;

                bool isM4a = mime.StartsWith("audio/mp4", StringComparison.OrdinalIgnoreCase);
                bool isWebm = mime.StartsWith("audio/webm", StringComparison.OrdinalIgnoreCase);
                bool beatAny = bitrate > highestAny;
                bool beatHighM4a = isM4a && bitrate > highestM4a;
                bool beatLowM4a = isM4a && bitrate < lowestM4a;
                bool beatHighWebm = isWebm && bitrate > highestWebm;
                if (!beatAny && !beatHighM4a && !beatLowM4a && !beatHighWebm) continue;

                string baseMime = mime;
                string codecs = "";
                int semi = mime.IndexOf(';');
                if (semi > 0)
                {
                    baseMime = mime.Substring(0, semi).Trim();
                    int cIdx = mime.IndexOf("codecs=", semi, StringComparison.OrdinalIgnoreCase);
                    if (cIdx >= 0)
                        codecs = mime.Substring(cIdx + 7).Trim().Trim('"');
                }
                int itag = 0;
                if (dict.ContainsKey("itag")) { try { itag = Convert.ToInt32(dict["itag"]); } catch { } }
                int sampleRate = 0;
                if (dict.ContainsKey("audioSampleRate")) { try { sampleRate = Convert.ToInt32(dict["audioSampleRate"]); } catch { } }
                long contentLength = 0;
                if (dict.ContainsKey("contentLength")) { try { contentLength = Convert.ToInt64(dict["contentLength"]); } catch { } }

                StreamFormatInfo cand = new StreamFormatInfo();
                cand.Url = url;
                cand.Client = clientName ?? "";
                cand.Profile = profileName ?? "";
                cand.UserAgent = userAgent ?? "";
                cand.Itag = itag;
                cand.MimeType = baseMime;
                cand.Codecs = codecs;
                cand.BitrateKbps = bitrate > 0 ? Math.Max(1, bitrate / 1000) : 0;
                cand.SampleRate = sampleRate;
                cand.LoudnessDb = loudnessDb;
                cand.ContentLength = contentLength;
                cand.Author = vdAuthor;
                cand.ChannelId = vdChannelId;
                cand.DurationSec = vdDurSec;

                if (beatAny) { highestAny = bitrate; bestAny = cand; }
                if (beatHighM4a) { highestM4a = bitrate; bestM4a = cand; }
                if (beatLowM4a) { lowestM4a = bitrate; lowM4a = cand; }
                if (beatHighWebm) { highestWebm = bitrate; bestWebm = cand; }
            }

            if (qualityMode == 0) return bestM4a ?? bestAny;
            if (qualityMode == 1) return lowM4a ?? bestM4a ?? bestAny;
            if (qualityMode == 2) return bestWebm ?? bestAny;
            return bestAny;
        }
        catch
        {
            return null;
        }
    }

}
