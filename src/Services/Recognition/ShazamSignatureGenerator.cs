using System;
using System.Collections.Generic;
using System.IO;

// 1:1 C# 5 port of shared/recognition/ShazamSignatureGenerator.kt
static class ShazamSignatureGenerator
{
    const int SampleRate = 16000;
    const int FftSize = 2048;
    const int FftOutputSize = FftSize / 2 + 1;
    const int MaxPeaks = 255;
    const double MaxTimeSeconds = 12.0;
    const int RingBufSize = 256;

    static readonly double[] Hanning = BuildHanning();

    static double[] BuildHanning()
    {
        double[] h = new double[FftSize];
        for (int i = 0; i < FftSize; i++)
            h[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * (i + 1) / 2049.0));
        return h;
    }

    public static string FromI16(byte[] samples)
    {
        if (samples == null || samples.Length < 2 || (samples.Length % 2) != 0)
            throw new ArgumentException("samples must be non-empty 16-bit little-endian PCM");
        int n = samples.Length / 2;
        short[] pcm = new short[n];
        for (int i = 0; i < n; i++)
        {
            int off = i * 2;
            pcm[i] = (short)((samples[off] & 0xff) | (samples[off + 1] << 8));
        }
        return new State().Process(pcm);
    }

    struct FrequencyPeak
    {
        public int FftPassNumber;
        public int PeakMagnitude;
        public int CorrectedPeakFrequencyBin;
    }

    sealed class State
    {
        readonly int[] samplesRing = new int[FftSize];
        int samplesPos = 0;
        readonly double[] fftReal = new double[FftSize];
        readonly double[] fftImag = new double[FftSize];
        readonly double[][] fftOutputs;
        int fftPos = 0;
        readonly double[][] spreadFfts;
        int spreadPos = 0;
        int spreadNumWritten = 0;
        int numSamples = 0;
        readonly List<FrequencyPeak>[] bandPeaks;
        int totalPeaks = 0;

        static readonly int[] SpreadOffsets = { -1, -3, -6 };
        static readonly int[] NeighborOffsets = { -10, -7, -4, -3, 1, 2, 5, 8 };
        static readonly int[] OtherOffsets = { -53, -45, 165, 172, 179, 186, 193, 200, 214, 221, 228, 235, 242, 249 };

        public State()
        {
            fftOutputs = new double[RingBufSize][];
            spreadFfts = new double[RingBufSize][];
            for (int i = 0; i < RingBufSize; i++)
            {
                fftOutputs[i] = new double[FftOutputSize];
                spreadFfts[i] = new double[FftOutputSize];
            }
            bandPeaks = new List<FrequencyPeak>[4];
            for (int b = 0; b < 4; b++) bandPeaks[b] = new List<FrequencyPeak>();
        }

        public string Process(short[] pcm)
        {
            int offset = 0;
            while (offset + 128 <= pcm.Length)
            {
                if ((double)numSamples / SampleRate >= MaxTimeSeconds && totalPeaks >= MaxPeaks) break;
                numSamples += 128;
                for (int i = offset; i < offset + 128; i++)
                {
                    samplesRing[samplesPos] = pcm[i];
                    samplesPos = (samplesPos + 1) % FftSize;
                }
                DoFft();
                DoPeakSpreadingAndRecognition();
                offset += 128;
            }
            return EncodeSignature();
        }

        void DoFft()
        {
            for (int i = 0; i < FftSize; i++)
            {
                fftReal[i] = samplesRing[(samplesPos + i) % FftSize] * Hanning[i];
                fftImag[i] = 0.0;
            }
            ComputeRfft(fftReal, fftImag, fftOutputs[fftPos]);
            fftPos = (fftPos + 1) % RingBufSize;
        }

        void DoPeakSpreadingAndRecognition()
        {
            int lastFftIdx = (fftPos - 1 + RingBufSize) % RingBufSize;
            double[] spread = spreadFfts[spreadPos];
            Array.Copy(fftOutputs[lastFftIdx], spread, FftOutputSize);
            for (int pos = 0; pos < FftOutputSize - 2; pos++)
                spread[pos] = Math.Max(spread[pos], Math.Max(spread[pos + 1], spread[pos + 2]));

            for (int pos = 0; pos < FftOutputSize; pos++)
            {
                double maxVal = spread[pos];
                for (int oi = 0; oi < SpreadOffsets.Length; oi++)
                {
                    int idx = ((spreadPos + SpreadOffsets[oi]) % RingBufSize + RingBufSize) % RingBufSize;
                    if (spreadFfts[idx][pos] > maxVal) maxVal = spreadFfts[idx][pos];
                    spreadFfts[idx][pos] = maxVal;
                }
            }

            spreadPos = (spreadPos + 1) % RingBufSize;
            spreadNumWritten++;
            if (spreadNumWritten < 47) return;

            double[] fftMinus46 = fftOutputs[(fftPos - 46 + RingBufSize * 2) % RingBufSize];
            double[] spreadMinus49 = spreadFfts[(spreadPos - 49 + RingBufSize * 2) % RingBufSize];
            for (int binPos = 10; binPos < FftOutputSize - 8; binPos++)
            {
                double fftValue = fftMinus46[binPos];
                if (fftValue < 1.0 / 64.0 || fftValue < spreadMinus49[binPos]) continue;

                double maxNeighbor = 0.0;
                for (int ni = 0; ni < NeighborOffsets.Length; ni++)
                    maxNeighbor = Math.Max(maxNeighbor, spreadMinus49[binPos + NeighborOffsets[ni]]);
                if (fftValue <= maxNeighbor) continue;

                for (int oi = 0; oi < OtherOffsets.Length; oi++)
                {
                    int idx = ((spreadPos + OtherOffsets[oi]) % RingBufSize + RingBufSize) % RingBufSize;
                    maxNeighbor = Math.Max(maxNeighbor, spreadFfts[idx][binPos - 1]);
                }
                if (fftValue <= maxNeighbor) continue;

                double peakMag = Math.Log(Math.Max(1.0 / 64.0, fftValue)) * 1477.3 + 6144.0;
                double peakMagBefore = Math.Log(Math.Max(1.0 / 64.0, fftMinus46[binPos - 1])) * 1477.3 + 6144.0;
                double peakMagAfter = Math.Log(Math.Max(1.0 / 64.0, fftMinus46[binPos + 1])) * 1477.3 + 6144.0;
                double denom = peakMag * 2.0 - peakMagBefore - peakMagAfter;
                double correctedBin = binPos * 64.0 + (Math.Abs(denom) > 1e-9 ? (peakMagAfter - peakMagBefore) * 32.0 / denom : 0.0);
                double freqHz = correctedBin * (SampleRate / 2.0 / 1024.0 / 64.0);

                int band;
                if (freqHz < 250.0) continue;
                else if (freqHz < 520.0) band = 0;
                else if (freqHz < 1450.0) band = 1;
                else if (freqHz < 3500.0) band = 2;
                else if (freqHz <= 5500.0) band = 3;
                else continue;

                bandPeaks[band].Add(new FrequencyPeak
                {
                    FftPassNumber = spreadNumWritten - 46,
                    PeakMagnitude = (int)peakMag,
                    CorrectedPeakFrequencyBin = (int)correctedBin
                });
                totalPeaks++;
            }
        }

        string EncodeSignature()
        {
            using (MemoryStream contentsStream = new MemoryStream())
            {
                for (int bandId = 0; bandId <= 3; bandId++)
                {
                    List<FrequencyPeak> peaks = bandPeaks[bandId];
                    if (peaks.Count == 0) continue;
                    byte[] peakBytes;
                    using (MemoryStream peakBuf = new MemoryStream())
                    {
                        int previous = 0;
                        for (int i = 0; i < peaks.Count; i++)
                        {
                            FrequencyPeak peak = peaks[i];
                            int diff = peak.FftPassNumber - previous;
                            if (diff >= 255)
                            {
                                peakBuf.WriteByte(0xff);
                                WriteLe32(peakBuf, peak.FftPassNumber);
                                previous = peak.FftPassNumber;
                            }
                            peakBuf.WriteByte((byte)((peak.FftPassNumber - previous) & 0xff));
                            WriteLe16(peakBuf, peak.PeakMagnitude);
                            WriteLe16(peakBuf, peak.CorrectedPeakFrequencyBin);
                            previous = peak.FftPassNumber;
                        }
                        peakBytes = peakBuf.ToArray();
                    }
                    WriteLe32(contentsStream, 0x60030040 + bandId);
                    WriteLe32(contentsStream, peakBytes.Length);
                    contentsStream.Write(peakBytes, 0, peakBytes.Length);
                    int pad = (4 - (peakBytes.Length % 4)) % 4;
                    for (int p = 0; p < pad; p++) contentsStream.WriteByte(0);
                }

                byte[] contents = contentsStream.ToArray();
                using (MemoryStream full = new MemoryStream())
                {
                    WriteLe32(full, unchecked((int)0xcafe2580));
                    WriteLe32(full, 0);
                    WriteLe32(full, contents.Length + 8);
                    WriteLe32(full, unchecked((int)0x94119c00));
                    for (int k = 0; k < 3; k++) WriteLe32(full, 0);
                    WriteLe32(full, 3 << 27);
                    for (int k = 0; k < 2; k++) WriteLe32(full, 0);
                    WriteLe32(full, (int)(numSamples + SampleRate * 0.24));
                    WriteLe32(full, (15 << 19) + 0x40000);
                    WriteLe32(full, 0x40000000);
                    WriteLe32(full, contents.Length + 8);
                    full.Write(contents, 0, contents.Length);

                    byte[] bytes = full.ToArray();
                    uint crc = Crc32(bytes, 8);
                    bytes[4] = (byte)(crc & 0xff);
                    bytes[5] = (byte)((crc >> 8) & 0xff);
                    bytes[6] = (byte)((crc >> 16) & 0xff);
                    bytes[7] = (byte)((crc >> 24) & 0xff);
                    return "data:audio/vnd.shazam.sig;base64," + Convert.ToBase64String(bytes);
                }
            }
        }
    }

    static void WriteLe32(Stream s, int value)
    {
        s.WriteByte((byte)(value & 0xff));
        s.WriteByte((byte)((value >> 8) & 0xff));
        s.WriteByte((byte)((value >> 16) & 0xff));
        s.WriteByte((byte)((value >> 24) & 0xff));
    }

    static void WriteLe16(Stream s, int value)
    {
        s.WriteByte((byte)(value & 0xff));
        s.WriteByte((byte)((value >> 8) & 0xff));
    }

    static uint Crc32(byte[] bytes, int offset)
    {
        uint crc = 0xffffffffu;
        for (int i = offset; i < bytes.Length; i++)
        {
            crc ^= bytes[i];
            for (int b = 0; b < 8; b++)
                crc = (crc & 1u) != 0u ? ((crc >> 1) ^ 0xedb88320u) : (crc >> 1);
        }
        return crc ^ 0xffffffffu;
    }

    static void ComputeRfft(double[] re, double[] im, double[] output)
    {
        int n = re.Length;
        int j = 0;
        for (int i = 1; i < n; i++)
        {
            int bit = n >> 1;
            while ((j & bit) != 0)
            {
                j ^= bit;
                bit >>= 1;
            }
            j ^= bit;
            if (i < j)
            {
                double tr = re[i]; re[i] = re[j]; re[j] = tr;
                double ti = im[i]; im[i] = im[j]; im[j] = ti;
            }
        }
        int len = 2;
        while (len <= n)
        {
            int half = len >> 1;
            double angle = -Math.PI / half;
            double baseRe = Math.Cos(angle);
            double baseIm = Math.Sin(angle);
            int i = 0;
            while (i < n)
            {
                double wRe = 1.0;
                double wIm = 0.0;
                for (int k = 0; k < half; k++)
                {
                    int u = i + k;
                    int v = u + half;
                    double oddRe = re[v] * wRe - im[v] * wIm;
                    double oddIm = re[v] * wIm + im[v] * wRe;
                    double evenRe = re[u];
                    double evenIm = im[u];
                    re[u] = evenRe + oddRe;
                    im[u] = evenIm + oddIm;
                    re[v] = evenRe - oddRe;
                    im[v] = evenIm - oddIm;
                    double newWRe = wRe * baseRe - wIm * baseIm;
                    wIm = wRe * baseIm + wIm * baseRe;
                    wRe = newWRe;
                }
                i += len;
            }
            len <<= 1;
        }
        double norm = (double)(1 << 17);
        for (int i = 0; i < output.Length; i++)
            output[i] = Math.Max((re[i] * re[i] + im[i] * im[i]) / norm, 1e-10);
    }
}
