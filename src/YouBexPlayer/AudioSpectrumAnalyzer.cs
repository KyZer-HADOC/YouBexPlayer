using System.Numerics;

namespace YouBexPlayer;

/// <summary>Smoothed energy of three frequency regions for one analysis frame.</summary>
public readonly record struct SpectrumInfo(double Bass, double Mid, double High, double Rms, bool Behind);

/// <summary>Strongest drum-like onset (0..1) of each region inside a time window. 0 = none.</summary>
public readonly record struct OnsetWindow(float Bass, float Mid, float High)
{
    public bool Any => Bass > 0f || Mid > 0f || High > 0f;
}

/// <summary>
/// Turns the PCM that the silent libVLC decoder produces into a time-indexed history of
/// spectrum frames (72 log bands) and drum onsets (kick / snare / hi-hat).
///
/// Every frame is stamped with its position in the track (sample counting), so the
/// visualizer can ask for "what is playing at media time T" and stay in sync with the main
/// player no matter how far ahead of the speakers the decoder runs. Because the decoder
/// is ahead, onsets are detected with a look-ahead of two frames (proper peak picking).
/// </summary>
public sealed class AudioSpectrumAnalyzer
{
    public const int BandCount = 72;

    private const int FftSize = 2048;
    private const int HopSize = 512;
    private const int SampleRate = 48000;
    private const int HistoryFrames = 900;           // ~9.6 s of frames
    private const double MinFrequency = 35d;
    private const double MaxFrequency = 17000d;
    private const int BassFirstBin = 2, BassLastBin = 7;        // ~47-164 Hz
    private const int MidFirstBin = 8, MidLastBin = 171;        // ~164 Hz - 4 kHz
    private const int HighFirstBin = 172, HighLastBin = 720;    // ~4 - 17 kHz

    private sealed class Frame
    {
        public double TimeMs;
        public readonly float[] Levels = new float[BandCount];
        public float Bass, Mid, High, Rms;
        public float OnBass, OnMid, OnHigh;
    }

    private sealed class OnsetTracker
    {
        private const int Window = 96;
        private readonly double[] _history = new double[Window];
        private readonly double[] _recent = new double[4];   // f(n), f(n-1), f(n-2), f(n-3)
        private readonly double _k;
        private readonly double _floor;
        private readonly int _refractory;
        private int _pos;
        private int _filled;
        private int _since = 1000;
        private double _runMax;

        public OnsetTracker(double k, double floor, int refractoryFrames)
        {
            _k = k;
            _floor = floor;
            _refractory = refractoryFrames;
            _runMax = floor * 4d;
        }

        public void Reset()
        {
            Array.Clear(_history);
            Array.Clear(_recent);
            _pos = 0;
            _filled = 0;
            _since = 1000;
            _runMax = _floor * 4d;
        }

        /// <summary>Feeds the flux of the newest frame; returns the strength of an onset at n-2.</summary>
        public float Push(double flux)
        {
            _recent[3] = _recent[2];
            _recent[2] = _recent[1];
            _recent[1] = _recent[0];
            _recent[0] = flux;

            _history[_pos] = flux;
            _pos = (_pos + 1) % Window;
            if (_filled < Window)
                _filled++;

            _runMax = Math.Max(_runMax * 0.99646d, Math.Max(flux, _floor * 4d)); // ~3 s decay @ 94 fps
            _since++;

            if (_filled < 12)
                return 0f;

            double mean = 0d;
            for (int i = 0; i < _filled; i++)
                mean += _history[i];
            mean /= _filled;

            double variance = 0d;
            for (int i = 0; i < _filled; i++)
            {
                double d = _history[i] - mean;
                variance += d * d;
            }

            double std = Math.Sqrt(variance / _filled);
            double threshold = mean + _k * std + _floor;
            double candidate = _recent[2];

            if (candidate > threshold
                && candidate > _recent[3]
                && candidate >= _recent[1]
                && _since > _refractory)
            {
                _since = 1;
                return (float)Math.Clamp(Math.Pow(candidate / _runMax, 0.8d), 0.2d, 1d);
            }

            return 0f;
        }
    }

    private readonly object _sync = new();
    private readonly float[] _sampleRing = new float[FftSize];
    private readonly Frame[] _history = new Frame[HistoryFrames];
    private readonly Complex[] _fft = new Complex[FftSize];
    private readonly double[] _hann = new double[FftSize];
    private readonly double[] _mag = new double[FftSize / 2 + 1];
    private readonly double[] _logNow = new double[FftSize / 2 + 1];
    private readonly double[] _logPrev = new double[FftSize / 2 + 1];
    private readonly double[] _tilt = new double[BandCount];
    private readonly double[] _bandCenter = new double[BandCount];
    private readonly double[] _bandLow = new double[BandCount];
    private readonly double[] _bandHigh = new double[BandCount];
    private readonly float[] _smoothed = new float[BandCount];
    private readonly OnsetTracker _kick = new(1.5d, 0.22d, 11);
    private readonly OnsetTracker _snare = new(1.4d, 0.16d, 9);
    private readonly OnsetTracker _hat = new(1.4d, 0.10d, 6);

    private int _head;
    private int _count;
    private int _writePosition;
    private int _samplesSinceAnalysis;
    private long _positionSamples;
    private long _seekBaseMs;
    private int _framesSinceReset;
    private double _agc = 0.004d;
    private float _recentSquareSum;
    private int _recentSquareCount;

    public AudioSpectrumAnalyzer()
    {
        for (int i = 0; i < HistoryFrames; i++)
            _history[i] = new Frame();

        for (int i = 0; i < FftSize; i++)
            _hann[i] = 0.5d * (1d - Math.Cos(2d * Math.PI * i / (FftSize - 1)));

        for (int b = 0; b < BandCount; b++)
        {
            _bandLow[b] = MinFrequency * Math.Pow(MaxFrequency / MinFrequency, (double)b / BandCount);
            _bandHigh[b] = MinFrequency * Math.Pow(MaxFrequency / MinFrequency, (double)(b + 1) / BandCount);
            _bandCenter[b] = Math.Sqrt(_bandLow[b] * _bandHigh[b]);
            // Music falls roughly 3 dB/octave; lift the top end so it is visible.
            _tilt[b] = Math.Pow(_bandCenter[b] / 200d, 0.5d);
        }
    }

    /// <summary>Called from the libVLC audio callback thread with interleaved S16 samples.</summary>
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
                _positionSamples++;

                _recentSquareSum += mono * mono;
                _recentSquareCount++;

                _samplesSinceAnalysis++;
                if (_samplesSinceAnalysis >= HopSize)
                {
                    _samplesSinceAnalysis = 0;
                    AnalyzeFrame();
                }
            }
        }
    }

    /// <summary>Full reset to the start of a track.</summary>
    public void Reset()
    {
        lock (_sync)
        {
            _seekBaseMs = 0;
            ClearLocked();
        }
    }

    /// <summary>The decoder flushed (seek / stop). Keeps the position set by <see cref="SeekTo"/>.</summary>
    public void Flush()
    {
        lock (_sync)
            ClearLocked();
    }

    /// <summary>Call right before seeking the decoder so new frames get the right media time.</summary>
    public void SeekTo(long milliseconds)
    {
        lock (_sync)
        {
            _seekBaseMs = Math.Max(0, milliseconds);
            ClearLocked();
        }
    }

    /// <summary>Latest levels (compatibility helper).</summary>
    public float[] GetLevels()
    {
        var result = new float[BandCount];
        lock (_sync)
        {
            if (_count > 0)
                Array.Copy(_history[(_head - 1 + HistoryFrames) % HistoryFrames].Levels, result, BandCount);
        }

        return result;
    }

    /// <summary>Spectrum at a media position (interpolated between frames). False when nothing is available.</summary>
    public bool Query(double mediaMs, float[] levels, out SpectrumInfo info)
    {
        lock (_sync)
        {
            info = default;
            if (_count == 0)
            {
                Array.Clear(levels);
                return false;
            }

            int newest = (_head - 1 + HistoryFrames) % HistoryFrames;
            Frame last = _history[newest];
            if (mediaMs >= last.TimeMs)
            {
                Array.Copy(last.Levels, levels, BandCount);
                info = new SpectrumInfo(last.Bass, last.Mid, last.High, last.Rms, mediaMs - last.TimeMs > 250d);
                return true;
            }

            for (int i = 1; i < _count; i++)
            {
                int index = (newest - i + HistoryFrames) % HistoryFrames;
                Frame f0 = _history[index];
                if (f0.TimeMs > mediaMs)
                    continue;

                Frame f1 = _history[(index + 1) % HistoryFrames];
                double span = f1.TimeMs - f0.TimeMs;
                float t = span > 0d ? (float)Math.Clamp((mediaMs - f0.TimeMs) / span, 0d, 1d) : 0f;

                for (int b = 0; b < BandCount; b++)
                    levels[b] = f0.Levels[b] + (f1.Levels[b] - f0.Levels[b]) * t;

                info = new SpectrumInfo(
                    f0.Bass + (f1.Bass - f0.Bass) * t,
                    f0.Mid + (f1.Mid - f0.Mid) * t,
                    f0.High + (f1.High - f0.High) * t,
                    f0.Rms + (f1.Rms - f0.Rms) * t,
                    false);
                return true;
            }

            Array.Clear(levels);
            return false;
        }
    }

    /// <summary>Strongest onsets with fromMs &lt; time &lt;= toMs.</summary>
    public OnsetWindow GetOnsets(double fromMs, double toMs)
    {
        float bass = 0f, mid = 0f, high = 0f;
        lock (_sync)
        {
            int newest = (_head - 1 + HistoryFrames) % HistoryFrames;
            for (int i = 0; i < _count; i++)
            {
                Frame f = _history[(newest - i + HistoryFrames) % HistoryFrames];
                if (f.TimeMs <= fromMs)
                    break;
                if (f.TimeMs > toMs)
                    continue;

                bass = Math.Max(bass, f.OnBass);
                mid = Math.Max(mid, f.OnMid);
                high = Math.Max(high, f.OnHigh);
            }
        }

        return new OnsetWindow(bass, mid, high);
    }

    // ------------------------------------------------------------------ internals

    private void ClearLocked()
    {
        Array.Clear(_sampleRing);
        Array.Clear(_logPrev);
        Array.Clear(_smoothed);
        _head = 0;
        _count = 0;
        _writePosition = 0;
        _samplesSinceAnalysis = 0;
        _positionSamples = _seekBaseMs * SampleRate / 1000;
        _framesSinceReset = 0;
        _recentSquareSum = 0f;
        _recentSquareCount = 0;
        _kick.Reset();
        _snare.Reset();
        _hat.Reset();
    }

    private void AnalyzeFrame()
    {
        for (int i = 0; i < FftSize; i++)
        {
            float sample = _sampleRing[(_writePosition + i) % FftSize];
            _fft[i] = new Complex(sample * _hann[i], 0d);
        }

        FastFourierTransform(_fft);

        for (int k = 0; k <= FftSize / 2; k++)
        {
            double magnitude = _fft[k].Magnitude / (FftSize / 2d);
            _mag[k] = magnitude;
            _logNow[k] = Math.Log(1d + 400d * magnitude);
        }

        Frame frame = _history[_head];
        frame.TimeMs = (_positionSamples - HopSize) * 1000d / SampleRate;
        frame.OnBass = frame.OnMid = frame.OnHigh = 0f;

        // 72 log bands. Narrow low bands are interpolated so they do not stair-step.
        double frameMax = 0d;
        Span<double> raw = stackalloc double[BandCount];
        for (int b = 0; b < BandCount; b++)
        {
            double firstPos = _bandLow[b] * FftSize / SampleRate;
            double lastPos = _bandHigh[b] * FftSize / SampleRate;
            double value;
            if (lastPos - firstPos < 1.5d)
            {
                value = MagnitudeAt((firstPos + lastPos) * 0.5d);
            }
            else
            {
                value = 0d;
                int first = Math.Max(1, (int)Math.Floor(firstPos));
                int last = Math.Min(FftSize / 2 - 1, (int)Math.Ceiling(lastPos));
                for (int k = first; k <= last; k++)
                    value = Math.Max(value, _mag[k]);
            }

            value *= _tilt[b];
            raw[b] = value;
            frameMax = Math.Max(frameMax, value);
        }

        // Slow auto-gain: quiet masters still fill the screen, loud ones do not clip.
        _agc = Math.Max(Math.Max(frameMax, _agc * 0.99823d), 0.004d); // ~6 s release
        for (int b = 0; b < BandCount; b++)
        {
            float target = (float)Math.Clamp(Math.Pow(raw[b] / _agc, 0.65d) * 1.12d, 0d, 1d);
            float previous = _smoothed[b];
            _smoothed[b] = target > previous
                ? (previous * 0.20f) + (target * 0.80f)
                : previous * 0.86f;
            frame.Levels[b] = _smoothed[b];
        }

        frame.Bass = Average(frame.Levels, 0, 14);
        frame.Mid = Average(frame.Levels, 14, 48);
        frame.High = Average(frame.Levels, 48, BandCount);
        frame.Rms = _recentSquareCount > 0
            ? (float)Math.Min(1d, Math.Sqrt(_recentSquareSum / _recentSquareCount) * 2.2d)
            : 0f;
        _recentSquareSum = 0f;
        _recentSquareCount = 0;

        _head = (_head + 1) % HistoryFrames;
        _count = Math.Min(_count + 1, HistoryFrames);
        _framesSinceReset++;

        // Spectral flux on log magnitudes (positive changes only), per region.
        if (_framesSinceReset >= 6)
        {
            float kick = _kick.Push(Flux(BassFirstBin, BassLastBin));
            float snare = _snare.Push(Flux(MidFirstBin, MidLastBin));
            float hat = _hat.Push(Flux(HighFirstBin, HighLastBin));

            // The tracker reports the peak two frames back: mark that frame.
            if (_count >= 3)
            {
                Frame target = _history[(_head - 3 + HistoryFrames) % HistoryFrames];
                if (kick > 0f) target.OnBass = kick;
                if (snare > 0f) target.OnMid = snare;
                if (hat > 0f) target.OnHigh = hat;
            }
        }

        Array.Copy(_logNow, _logPrev, _logNow.Length);
    }

    private double Flux(int firstBin, int lastBin)
    {
        double sum = 0d;
        for (int k = firstBin; k <= lastBin; k++)
        {
            double rise = _logNow[k] - _logPrev[k];
            if (rise > 0d)
                sum += rise;
        }

        return sum / (lastBin - firstBin + 1);
    }

    private double MagnitudeAt(double binPosition)
    {
        int index = (int)Math.Floor(binPosition);
        index = Math.Clamp(index, 1, FftSize / 2 - 2);
        double fraction = Math.Clamp(binPosition - index, 0d, 1d);
        return _mag[index] * (1d - fraction) + _mag[index + 1] * fraction;
    }

    private static float Average(float[] values, int from, int to)
    {
        float sum = 0f;
        for (int i = from; i < to; i++)
            sum += values[i];
        return sum / (to - from);
    }

    private static void FastFourierTransform(Complex[] values)
    {
        int length = values.Length;

        for (int i = 1, j = 0; i < length; i++)
        {
            int bit = length >> 1;
            for (; (j & bit) != 0; bit >>= 1)
                j ^= bit;
            j ^= bit;

            if (i < j)
                (values[i], values[j]) = (values[j], values[i]);
        }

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
