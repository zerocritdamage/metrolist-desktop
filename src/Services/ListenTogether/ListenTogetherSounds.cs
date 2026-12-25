using System;
using System.IO;
using System.Media;
using System.Text;
using System.Threading;

static class ListenTogetherSounds
{
    private static readonly object _playLock = new object();
    private static readonly object _waitLock = new object();
    private static readonly object _reqAlertLock = new object();
    private static System.Threading.Timer _waitTimer;
    private static System.Threading.Timer _reqAlertTimer;
    private static readonly byte[] JoinRequestWav = BuildChimeWav(new double[] { 659.25, 830.61, 987.77 }, 0.085, 0.26);
    private static readonly byte[] UserJoinedWav = BuildChimeWav(new double[] { 523.25, 783.99 }, 0.110, 0.24);
    private static readonly byte[] UserDisconnectedWav = BuildChimeWav(new double[] { 659.25, 440.00 }, 0.110, 0.22);
    private static readonly byte[] WaitingApprovalWav = BuildChimeWav(new double[] { 493.88, 587.33 }, 0.145, 0.17);

    public static void StartWaitingForApprovalSound()
    {
        if (!ListenTogetherService.SoundAlertsEnabled) return;
        lock (_waitLock)
        {
            try { if (_waitTimer != null) _waitTimer.Dispose(); } catch { }
            _waitTimer = new System.Threading.Timer(delegate
            {
                if (!ListenTogetherService.WaitingForApproval || !ListenTogetherService.SoundAlertsEnabled)
                {
                    StopWaitingForApprovalSound();
                    return;
                }
                PlayAsync(WaitingApprovalWav);
            }, null, 120, 1600);
        }
    }

    public static void StopWaitingForApprovalSound()
    {
        lock (_waitLock)
        {
            try { if (_waitTimer != null) _waitTimer.Dispose(); } catch { }
            _waitTimer = null;
        }
    }

    public static void StartJoinRequestAlertLoop()
    {
        if (!ListenTogetherService.SoundAlertsEnabled) return;
        lock (_reqAlertLock)
        {
            if (_reqAlertTimer != null) return;
            _reqAlertTimer = new System.Threading.Timer(delegate
            {
                if (!ListenTogetherService.IsConnected || !ListenTogetherService.IsHost ||
                    !ListenTogetherService.SoundAlertsEnabled ||
                    ListenTogetherService.GetPendingJoinRequestsSnapshot().Count == 0)
                {
                    StopJoinRequestAlertLoop();
                    return;
                }
                PlayAsync(JoinRequestWav);
            }, null, 0, 1800);
        }
    }

    public static void StopJoinRequestAlertLoop()
    {
        lock (_reqAlertLock)
        {
            try { if (_reqAlertTimer != null) _reqAlertTimer.Dispose(); } catch { }
            _reqAlertTimer = null;
        }
    }

    public static void PlayUserJoined()
    {
        PlayAsync(UserJoinedWav);
    }

    public static void PlayUserDisconnected()
    {
        PlayAsync(UserDisconnectedWav);
    }

    private static void PlayAsync(byte[] wavBytes)
    {
        if (!ListenTogetherService.SoundAlertsEnabled || wavBytes == null || wavBytes.Length == 0)
            return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            lock (_playLock)
            {
                try
                {
                    using (MemoryStream ms = new MemoryStream(wavBytes))
                    using (SoundPlayer sp = new SoundPlayer(ms))
                    {
                        sp.PlaySync();
                    }
                }
                catch { }
            }
        });
    }

    private static byte[] BuildChimeWav(double[] noteHz, double stepSec, double gain)
    {
        int sampleRate = 44100;
        double tailSec = 0.24;
        double totalSec = (noteHz.Length - 1) * stepSec + tailSec;
        int totalSamples = (int)(totalSec * sampleRate);
        int dataBytes = totalSamples * 2;
        byte[] wav = new byte[44 + dataBytes];

        // RIFF / WAVE 16-bit mono PCM header
        WriteAscii(wav, 0, "RIFF");
        WriteInt32(wav, 4, 36 + dataBytes);
        WriteAscii(wav, 8, "WAVE");
        WriteAscii(wav, 12, "fmt ");
        WriteInt32(wav, 16, 16);
        WriteInt16(wav, 20, 1);
        WriteInt16(wav, 22, 1);
        WriteInt32(wav, 24, sampleRate);
        WriteInt32(wav, 28, sampleRate * 2);
        WriteInt16(wav, 32, 2);
        WriteInt16(wav, 34, 16);
        WriteAscii(wav, 36, "data");
        WriteInt32(wav, 40, dataBytes);

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double mix = 0.0;
            for (int n = 0; n < noteHz.Length; n++)
            {
                double start = n * stepSec;
                double dt = t - start;
                if (dt < 0.0) continue;
                double atk = dt < 0.008 ? (dt / 0.008) : 1.0;
                double env = atk * Math.Exp(-dt * 12.0);
                double f = noteHz[n];
                double wave = 0.80 * Math.Sin(2.0 * Math.PI * f * dt)
                            + 0.20 * Math.Sin(2.0 * Math.PI * (f * 2.0) * dt);
                mix += wave * env;
            }
            double val = Math.Max(-0.98, Math.Min(0.98, mix * gain));
            short pcm = (short)Math.Round(val * 32767.0);
            int off = 44 + i * 2;
            wav[off] = (byte)(pcm & 0xFF);
            wav[off + 1] = (byte)((pcm >> 8) & 0xFF);
        }
        return wav;
    }

    private static void WriteAscii(byte[] buf, int offset, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        Array.Copy(bytes, 0, buf, offset, bytes.Length);
    }

    private static void WriteInt32(byte[] buf, int offset, int value)
    {
        buf[offset] = (byte)(value & 0xFF);
        buf[offset + 1] = (byte)((value >> 8) & 0xFF);
        buf[offset + 2] = (byte)((value >> 16) & 0xFF);
        buf[offset + 3] = (byte)((value >> 24) & 0xFF);
    }

    private static void WriteInt16(byte[] buf, int offset, short value)
    {
        buf[offset] = (byte)(value & 0xFF);
        buf[offset + 1] = (byte)((value >> 8) & 0xFF);
    }
}
