using System;
using System.IO;
using System.Net;
using System.Net.Sockets;

// Maps raw exceptions to short, user-facing messages. Raw text belongs in logs only.
static class ErrorText
{
    const int ErrDiskFull = unchecked((int)0x80070070);
    const int ErrHandleDiskFull = unchecked((int)0x80070027);

    public static string Friendly(Exception ex)
    {
        if (ex == null) return "Something went wrong.";
        Exception root = ex;
        while (root.InnerException != null) root = root.InnerException;

        WebException we = ex as WebException ?? root as WebException;
        if (we != null)
        {
            HttpWebResponse hr = we.Response as HttpWebResponse;
            if (hr != null)
            {
                int code = (int)hr.StatusCode;
                if (code == 403 || code == 401) return "YouTube refused the request. Try again later.";
                if (code == 404 || code == 410) return "This song is no longer available.";
                if (code == 429) return "Too many requests. Wait a moment and try again.";
                if (code >= 500) return "The server had a problem. Try again later.";
            }
            if (we.Status == WebExceptionStatus.Timeout) return "The server took too long to respond.";
            if (we.Status == WebExceptionStatus.NameResolutionFailure || we.Status == WebExceptionStatus.ConnectFailure)
                return "Can't reach the server. Check your network or VPN.";
            return "Connection lost. Check your network or VPN and try again.";
        }
        if (ex is TimeoutException || root is TimeoutException) return "The server took too long to respond.";
        if (ex is UnauthorizedAccessException) return "Couldn't save the file. Check folder permissions.";
        if (ex is IOException || root is SocketException)
        {
            int hr2 = ex.HResult;
            if (hr2 == ErrDiskFull || hr2 == ErrHandleDiskFull) return "Not enough disk space to save the file.";
            if (ex is DirectoryNotFoundException || ex is PathTooLongException) return "Couldn't save the file. Check the downloads folder.";
            return "Connection lost. Check your network or VPN and try again.";
        }
        return "Something went wrong. Please try again.";
    }

    public static int GetHttpStatusCode(Exception ex)
    {
        Exception cur = ex;
        while (cur != null)
        {
            WebException we = cur as WebException;
            if (we != null)
            {
                HttpWebResponse hr = we.Response as HttpWebResponse;
                if (hr != null) return (int)hr.StatusCode;
            }
            cur = cur.InnerException;
        }
        return 0;
    }

    // True for HTTP auth/rate-limit/CDN rejections that need client rotation or fresh session,
    // plus transient dropped connections, resets, and timeouts.
    public static bool IsRetryableDownloadError(Exception ex, out bool shouldRefreshClient)
    {
        shouldRefreshClient = false;
        if (ex == null) return false;
        int code = GetHttpStatusCode(ex);
        if (code == 401 || code == 403 || code == 410 || code == 429)
        {
            shouldRefreshClient = true;
            return true;
        }
        if (code >= 500) return true;
        if (code == 400 || code == 404) return false;
        return IsTransient(ex);
    }

    // True for dropped connections, resets and timeouts that are worth an automatic retry.
    public static bool IsTransient(Exception ex)
    {
        if (ex == null) return false;
        Exception root = ex;
        while (root.InnerException != null) root = root.InnerException;
        WebException we = ex as WebException ?? root as WebException;
        if (we != null)
        {
            HttpWebResponse hr = we.Response as HttpWebResponse;
            if (hr != null) return (int)hr.StatusCode >= 500;
            return we.Status != WebExceptionStatus.NameResolutionFailure;
        }
        if (ex is TimeoutException || root is SocketException) return true;
        if (ex is IOException)
        {
            if (ex is DirectoryNotFoundException || ex is PathTooLongException || ex is FileNotFoundException) return false;
            return ex.HResult != ErrDiskFull && ex.HResult != ErrHandleDiskFull;
        }
        return false;
    }
}
