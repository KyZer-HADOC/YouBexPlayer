using System.Numerics;

namespace YouBexPlayer;

/// <summary>
/// Builds logarithmic frequency bands from the PCM samples decoded by libVLC.
/// This is intentionally small and self-contained so the visualizer does not
/// need to read the system audio loopback device.
/// </summary>
public sealed class AudioSpectrumAnalyzer
{
    private const int FftSize = 2048;
    private const int BandCount = 72;
    private const int HopSize = 512;
    private const int SampleRate = 48000;

    private readonly object _sync = new();
    private readonly float[] _sampleRing = new float[FftSize];
    private readonly float[] _levels = new float[BandCount];
    private int _writePosition;
    private int _samplesSinceAnalysis;

    public void PushPcm(byte[] pcm, int byteCount, int channels)
    {
        if (pcm is null || channels < 1 || byteCount < channels * 2)
            return;

        int frameBytes = channels * 2;
        int usableBytes = byteCount - (byteCount % frameBytes);

        lock (_sync)
        {
            for (int offset = 0; offset < usableBytes; offset += frameBytes)
            {
                float mono = 0f;

                for (int channel = 0; channel < channels; channel++)
                {
                    int sampleOffset = offset + (channel * 2);
                    short sample = (short)(pcm[sampleOffset] | (pcm[sampleOffset + 1] << 8));
                    mono += sample / 32768f;
                }

                mono /= channels;
                _sampleRing[_writePosition] = mono;
                _writePosition = (_writePosition + 1) % FftSize;

                _samplesSinceAnalysis++;
                if (_samplesSinceAnalysis >= HopSize)
                {
                    _samplesSinceAnalysis = 0;
                    AnalyzeFrame();
                }
            }
        }
    }

    public float[] GetLevels()
    {
        lock (_sync)
            return (float[])_levels.Clone();
    }

    public void Reset()
    {
        lock (_sync)
        {
            Array.Clear(_sampleRing);
            Array.Clear(_levels);
            _writePosition = 0;
            _samplesSinceAnalysis = 0;
        }
    }

    private void AnalyzeFrame()
    {
        var fft = new Complex[FftSize];

        // Read the ring oldest-to-newest and apply a Hann window to reduce leakage.
        for (int i = 0; i < FftSize; i++)
        {
            float sample = _sampleRing[(_writePosition + i) % FftSize];
            double window = 0.5d * (1d - Math.Cos((2d * Math.PI * i) / (FftSize - 1)));
            fft[i] = new Complex(sample * window, 0d);
        }

        FastFourierTransform(fft);

        const double minFrequency = 35d;
        const double maxFrequency = 17000d;

        for (int band = 0; band < BandCount; band++)
        {
            double low = minFrequency * Math.Pow(maxFrequency / minFrequency, (double)band / BandCount);
            double high = minFrequency * Math.Pow(maxFrequency / minFrequency, (double)(band + 1) / BandCount);

            int firstBin = Math.Max(1, (int)Math.Floor(low * FftSize / SampleRate));
            int lastBin = Math.Min((FftSize / 2) - 1, (int)Math.Ceiling(high * FftSize / SampleRate));

            double peak = 0d;
            for (int bin = firstBin; bin <= lastBin; bin++)
            {
                double magnitude = fft[bin].Magnitude / (FftSize / 2d);
                if (magnitude > peak)
                    peak = magnitude;
            }

            // A gentle curve makes quiet tracks visible without flattening strong beats.
            float target = (float)Math.Clamp(Math.Pow(peak * 10d, 0.42d), 0d, 1d);
            float previous = _levels[band];
            _levels[band] = target > previous
                ? (previous * 0.28f) + (target * 0.72f)
                : previous * 0.84f;
        }
    }

    private static void FastFourierTransform(Complex[] values)
    {
        int length = values.Length;

        // Bit-reversal permutation.
        for (int i = 1, j = 0; i < length; i++)
        {
            int bit = length >> 1;
            for (; (j & bit) != 0; bit >>= 1)
                j ^= bit;
            j ^= bit;

            if (i < j)
                (values[i], values[j]) = (values[j], values[i]);
        }

        // Iterative radix-2 Cooley-Tukey FFT.
        for (int blockSize = 2; blockSize <= length; blockSize <<= 1)
        {
            double angle = -2d * Math.PI / blockSize;
            Complex step = new(Math.Cos(angle), Math.Sin(angle));
            int halfBlock = blockSize >> 1;

            for (int block = 0; block < length; block += blockSize)
            {
                Complex twiddle = Complex.One;

                for (int index = 0; index < halfBlock; index++)
                {
                    Complex even = values[block + index];
                    Complex odd = twiddle * values[block + index + halfBlock];

                    values[block + index] = even + odd;
                    values[block + index + halfBlock] = even - odd;
                    twiddle *= step;
                }
            }
        }
    }
}
