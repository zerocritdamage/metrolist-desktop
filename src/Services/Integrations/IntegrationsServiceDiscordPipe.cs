using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

static partial class IntegrationsService
{
    public static void ClearDiscordPresence()
    {
        EnqueueRpcState(new PendingRpcState { Clear = true });
    }

    public static void ShutdownDiscordRpc()
    {
        _rpcShuttingDown = true;
        lock (_rpcLock)
        {
            try { ClearDiscordInternal(); } catch { }
            CloseDiscordPipe();
        }
    }

    private static void ClearDiscordInternal()
    {
        if (_pipe == null || !_pipe.IsConnected) return;
        string json = "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + Process.GetCurrentProcess().Id + ",\"activity\":null},\"nonce\":\"" + Guid.NewGuid().ToString() + "\"}";
        SendDiscordFrame(1, json);
        DiscordStatus = DiscordRpcEnabled ? "Connected (Idle)" : "Disabled";
    }

    private static bool EnsureDiscordPipe(List<string> deferredFrames)
    {
        if (_pipe != null && _pipe.IsConnected) return true;
        CloseDiscordPipe();
        for (int i = 0; i < 4; i++)
        {
            try
            {
                NamedPipeClientStream p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.None);
                p.Connect(250);
                _pipe = p;
                string handshake = "{\"v\":1,\"client_id\":\"" + MetrolistDiscordClientId + "\"}";
                SendDiscordFrame(0, handshake);
                string hsReply = WaitReadDiscordReply(120);
                if (!string.IsNullOrEmpty(hsReply) && deferredFrames != null) deferredFrames.Add(hsReply);

                string sub = "{\"cmd\":\"SUBSCRIBE\",\"evt\":\"ACTIVITY_JOIN\",\"nonce\":\"" + Guid.NewGuid().ToString() + "\"}";
                SendDiscordFrame(1, sub);
                string subReply = WaitReadDiscordReply(90);
                if (!string.IsNullOrEmpty(subReply) && deferredFrames != null) deferredFrames.Add(subReply);

                string subReq = "{\"cmd\":\"SUBSCRIBE\",\"evt\":\"ACTIVITY_JOIN_REQUEST\",\"nonce\":\"" + Guid.NewGuid().ToString() + "\"}";
                SendDiscordFrame(1, subReq);
                string subReqReply = WaitReadDiscordReply(90);
                if (!string.IsNullOrEmpty(subReqReply) && deferredFrames != null) deferredFrames.Add(subReqReply);

                DiscordStatus = "Connected";
                _pipeConnected = true;
                EnsureIpcReaderThread();
                return true;
            }
            catch { }
        }
        DiscordStatus = "Discord not running";
        return false;
    }

    private static void EnsureIpcReaderThread()
    {
        if (_ipcReaderRunning || _rpcShuttingDown) return;
        _ipcReaderRunning = true;
        Thread t = new Thread(delegate()
        {
            try
            {
                while (!_rpcShuttingDown)
                {
                    Thread.Sleep(150);
                    if (_rpcShuttingDown || !DiscordRpcEnabled) continue;
                    List<string> frames = null;
                    lock (_rpcLock)
                    {
                        if (_pipe != null && _pipe.IsConnected)
                        {
                            frames = new List<string>();
                            DrainDiscordPipe(frames);
                        }
                    }
                    if (frames != null && frames.Count > 0)
                        DispatchIncomingFrames(frames);
                }
            }
            catch { }
            finally { _ipcReaderRunning = false; }
        });
        t.IsBackground = true;
        t.Start();
    }

    private static void DrainDiscordPipe(List<string> capturedFrames)
    {
        try
        {
            while (_pipe != null && _pipe.IsConnected)
            {
                uint avail;
                if (!PeekNamedPipe(_pipe.SafePipeHandle, IntPtr.Zero, 0, IntPtr.Zero, out avail, IntPtr.Zero) || avail < 8)
                    break;
                string f = ReadDiscordFrame();
                if (f == null) break;
                if (capturedFrames != null && f.Length > 0) capturedFrames.Add(f);
            }
        }
        catch { }
    }

    private static void DispatchIncomingFrames(List<string> frames)
    {
        if (frames == null || frames.Count == 0) return;
        for (int i = 0; i < frames.Count; i++)
        {
            ProcessIncomingDiscordFrame(frames[i]);
        }
    }

    private static void ProcessIncomingDiscordFrame(string frame)
    {
        if (string.IsNullOrEmpty(frame)) return;
        if (frame.IndexOf("ACTIVITY_JOIN", StringComparison.OrdinalIgnoreCase) < 0) return;
        if (frame.IndexOf("DISPATCH", StringComparison.OrdinalIgnoreCase) < 0) return;
        try
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            Dictionary<string, object> root = js.DeserializeObject(frame) as Dictionary<string, object>;
            if (root == null) return;
            object cmdObj, evtObj;
            string cmd = root.TryGetValue("cmd", out cmdObj) ? Convert.ToString(cmdObj) : "";
            string evt = root.TryGetValue("evt", out evtObj) ? Convert.ToString(evtObj) : "";
            if (!string.Equals(cmd, "DISPATCH", StringComparison.OrdinalIgnoreCase))
                return;

            object dataObj;
            if (!root.TryGetValue("data", out dataObj)) return;
            Dictionary<string, object> data = dataObj as Dictionary<string, object>;
            if (data == null) return;

            if (string.Equals(evt, "ACTIVITY_JOIN_REQUEST", StringComparison.OrdinalIgnoreCase))
            {
                object userObj;
                Dictionary<string, object> user = data.TryGetValue("user", out userObj) ? (userObj as Dictionary<string, object>) : null;
                object uidObj = null;
                if (user != null && user.TryGetValue("id", out uidObj))
                {
                    string uid = Convert.ToString(uidObj);
                    if (!string.IsNullOrEmpty(uid))
                    {
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            lock (_rpcLock)
                            {
                                try
                                {
                                    if (_pipe != null && _pipe.IsConnected)
                                    {
                                        string invite = "{\"cmd\":\"SEND_ACTIVITY_JOIN_INVITE\",\"args\":{\"user_id\":\"" + Util.EscapeJson(uid, true) + "\"},\"nonce\":\"" + Guid.NewGuid().ToString() + "\"}";
                                        SendDiscordFrame(1, invite);
                                    }
                                }
                                catch { }
                            }
                        });
                    }
                }
                return;
            }

            if (!string.Equals(evt, "ACTIVITY_JOIN", StringComparison.OrdinalIgnoreCase))
                return;

            object secObj;
            if (!data.TryGetValue("secret", out secObj)) return;
            string secret = Convert.ToString(secObj);
            if (string.IsNullOrEmpty(secret)) return;

            DateTime now = DateTime.UtcNow;
            if (string.Equals(_lastJoinSecret, secret, StringComparison.Ordinal) &&
                (now - _lastJoinAt).TotalMilliseconds < 1500)
                return;
            _lastJoinSecret = secret;
            _lastJoinAt = now;

            Action<string> cb = DiscordJoinRequested;
            if (cb != null) cb(secret);
        }
        catch { }
    }

    private static string WaitReadDiscordReply(int maxWaitMs)
    {
        try
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(maxWaitMs);
            while (_pipe != null && _pipe.IsConnected && DateTime.UtcNow < deadline)
            {
                uint avail;
                if (PeekNamedPipe(_pipe.SafePipeHandle, IntPtr.Zero, 0, IntPtr.Zero, out avail, IntPtr.Zero) && avail >= 8)
                    return ReadDiscordFrame();
                Thread.Sleep(15);
            }
        }
        catch { }
        return null;
    }

    private static string ReadDiscordFrame()
    {
        if (_pipe == null || !_pipe.IsConnected) return null;
        byte[] header = new byte[8];
        int r = 0;
        while (r < 8)
        {
            int n = _pipe.Read(header, r, 8 - r);
            if (n <= 0) return null;
            r += n;
        }
        int len = BitConverter.ToInt32(header, 4);
        if (len <= 0 || len > 1024 * 1024) return "";
        byte[] payload = new byte[len];
        int p = 0;
        while (p < len)
        {
            int n = _pipe.Read(payload, p, len - p);
            if (n <= 0) break;
            p += n;
        }
        return Encoding.UTF8.GetString(payload, 0, p);
    }

    private static void SendDiscordFrame(int op, string json)
    {
        if (_pipe == null || !_pipe.IsConnected) return;
        byte[] payload = Encoding.UTF8.GetBytes(json);
        byte[] header = new byte[8];
        Array.Copy(BitConverter.GetBytes(op), 0, header, 0, 4);
        Array.Copy(BitConverter.GetBytes(payload.Length), 0, header, 4, 4);
        _pipe.Write(header, 0, 8);
        _pipe.Write(payload, 0, payload.Length);
        _pipe.Flush();
    }

    private static void CloseDiscordPipe()
    {
        _pipeConnected = false;
        _rpcCapsSettled = false;
        try { if (_pipe != null) _pipe.Dispose(); } catch { }
        _pipe = null;
    }
}
