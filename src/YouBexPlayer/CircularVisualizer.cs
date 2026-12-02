using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YouBexPlayer;

/// <summary>
/// Dark, audio-reactive circular visualizer with a restrained neon plasma ring,
/// a floating particle field and slow ambient light. The background deliberately
/// avoids the large cartoon-like ribbons and illustrated flame shapes.
/// </summary>
public sealed class CircularVisualizer : FrameworkElement
{
    private const double Tau = Math.PI * 2d;
    private const int RingSamples = 320;

    private static readonly Color[] Palette =
    {
        Color.FromRgb(138, 42, 255),
        Color.FromRgb(194, 54, 255),
        Color.FromRgb(239, 45, 216),
        Color.FromRgb(106, 86, 255),
        Color.FromRgb(83, 70, 210)
    };

    private static readonly Particle[] Particles = CreateParticles();
    private static readonly ImageSource? AppLogo = LoadLogo();

    private float[] _levels = new float[72];
    private bool _playing;
    private double _phase;
    private double _energy;

    public void UpdateSpectrum(float[] levels, bool isPlaying)
    {
        _levels = levels is { Length: > 0 } ? levels : new float[72];
        _playing = isPlaying;

        double average = 0d;
        int count = Math.Min(24, _levels.Length);
        for (int i = 0; i < count; i++)
            average += Math.Clamp(_levels[i], 0f, 1f);
        average = count == 0 ? 0d : average / count;

        _energy += (average > _energy ? 0.24d : 0.075d) * (average - _energy);
        _phase += isPlaying ? 0.045d : 0.009d;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 20d || height < 20d)
            return;

        double size = Math.Min(width, height);
        Point center = new(width * 0.5d, height * 0.5d);
        double ringRadius = size * 0.325d;
        double discRadius = size * 0.225d;
        double beat = _playing ? _energy : 0.012d;

        DrawBackground(dc, width, height, size, center);
        DrawParticleField(dc, width, height, size);
        DrawAmbientLights(dc, width, height, size);
        DrawOuterAura(dc, center, ringRadius, size, beat);
        DrawAudioRing(dc, center, ringRadius, size, beat);
        DrawOrbitSparks(dc, center, ringRadius, size);
        DrawMedallion(dc, center, discRadius, size, beat);
    }

    private void DrawBackground(DrawingContext dc, double width, double height, double size, Point center)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(2, 2, 6)), null,
            new Rect(0d, 0d, width, height));

        // Very low-contrast moving nebula haze: the stage stays almost black.
        double driftX = Math.Sin(_phase * 0.13d);
        double driftY = Math.Cos(_phase * 0.10d);
        DrawGlow(dc,
            new Point(width * (0.27d + driftX * 0.055d), height * (0.34d + driftY * 0.035d)),
            size * 0.74d, Color.FromArgb(26, 93, 27, 190));
        DrawGlow(dc,
            new Point(width * (0.78d - driftY * 0.045d), height * (0.69d + driftX * 0.04d)),
            size * 0.62d, Color.FromArgb(20, 38, 31, 156));
        DrawGlow(dc,
            new Point(width * 0.50d, height * (0.53d + Math.Sin(_phase * 0.08d) * 0.025d)),
            size * 0.48d, Color.FromArgb(16, 143, 23, 198));

        // Dark vignette keeps the eye on the central circular visualizer.
        var vignette = new RadialGradientBrush
        {
            Center = new Point(0.5d, 0.5d),
            GradientOrigin = new Point(0.5d, 0.5d),
            RadiusX = 0.72d,
            RadiusY = 0.90d
        };
        vignette.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.18d));
        vignette.GradientStops.Add(new GradientStop(Color.FromArgb(18, 0, 0, 4), 0.58d));
        vignette.GradientStops.Add(new GradientStop(Color.FromArgb(188, 0, 0, 4), 1d));
        dc.DrawRectangle(vignette, null, new Rect(0d, 0d, width, height));
    }

    private void DrawParticleField(DrawingContext dc, double width, double height, double size)
    {
        for (int i = 0; i < Particles.Length; i++)
        {
            Particle particle = Particles[i];

            double x = particle.X + _phase * particle.Speed * 0.0022d;
            x -= Math.Floor(x);

            double y = particle.Y
                + Math.Sin(_phase * particle.Twinkle + particle.Seed) * particle.Drift
                + _phase * particle.Speed * 0.00012d;
            y -= Math.Floor(y);

            double twinkle = 0.18d + 0.82d *
                (0.5d + 0.5d * Math.Sin(_phase * particle.Twinkle + particle.Seed));
            byte alpha = (byte)Math.Clamp(particle.Alpha * twinkle, 5d, 112d);
            double radius = size * particle.Radius;
            Point point = new(x * width, y * height);

            if (i % 19 == 0)
            {
                // A few tiny drifting star streaks, not thick decorative ribbons.
                double streak = size * (0.006d + particle.Radius * 1.6d);
                var pen = new Pen(
                    new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.48d),
                        particle.Color.R, particle.Color.G, particle.Color.B)),
                    Math.Max(0.55d, size * 0.0014d))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                dc.DrawLine(pen, point,
                    new Point(point.X - streak, point.Y + streak * 0.32d));
            }

            dc.DrawEllipse(
                new SolidColorBrush(Color.FromArgb(alpha,
                    particle.Color.R, particle.Color.G, particle.Color.B)),
                null, point, radius, radius);
        }
    }

    private void DrawAmbientLights(DrawingContext dc, double width, double height, double size)
    {
        // Small floating points of light give the backdrop depth without
        // filling it with large cartoon shapes.
        for (int i = 0; i < 12; i++)
        {
            double phase = _phase * (0.10d + (i % 4) * 0.025d) + i * 1.73d;
            double x = 0.08d + (i * 0.173d) % 0.84d;
            double y = 0.16d + (i * 0.291d) % 0.68d;
            x += Math.Sin(phase) * 0.022d;
            y += Math.Cos(phase * 0.83d) * 0.026d;

            Color color = Palette[i % Palette.Length];
            byte alpha = (byte)(9d + 10d * (0.5d + 0.5d * Math.Sin(phase)));
            double radius = size * (0.012d + (i % 3) * 0.004d);
            DrawGlow(dc, new Point(x * width, y * height), radius * 2.2d,
                Color.FromArgb(alpha, color.R, color.G, color.B));
        }
    }

    private void DrawOuterAura(DrawingContext dc, Point center, double radius, double size, double beat)
    {
        double pulse = 1d + Math.Sin(_phase * 0.75d) * 0.012d + beat * 0.045d;
        DrawGlow(dc, center, radius * (1.82d * pulse),
            Color.FromArgb((byte)Math.Clamp(18d + beat * 38d, 18d, 62d), 131, 35, 255));
        DrawGlow(dc, center, radius * (1.30d * pulse),
            Color.FromArgb((byte)Math.Clamp(20d + beat * 48d, 20d, 76d), 205, 36, 240));
    }

    private void DrawAudioRing(DrawingContext dc, Point center, double radius, double size, double beat)
    {
        Geometry wave = CreateWaveRing(center, radius, size, beat, 0d);
        Geometry inner = CreateWaveRing(center, radius * 0.925d, size, beat * 0.35d, 1.7d);
        Geometry outer = CreateWaveRing(center, radius * 1.075d, size, beat * 0.55d, 3.2d);

        DrawRingStroke(dc, outer,
            Color.FromArgb(34, 124, 68, 255), Math.Max(2d, size * 0.018d));
        DrawRingStroke(dc, outer,
            Color.FromArgb(82, 149, 72, 255), Math.Max(0.9d, size * 0.003d));

        DrawRingStroke(dc, wave,
            Color.FromArgb((byte)Math.Clamp(30d + beat * 45d, 30d, 78d), 174, 34, 255),
            size * (0.050d + beat * 0.035d));
        DrawRingStroke(dc, wave,
            Color.FromArgb(135, 185, 48, 255), size * 0.014d);
        DrawRingStroke(dc, wave,
            Color.FromArgb(238, 220, 151, 255), Math.Max(1.15d, size * 0.0033d));

        DrawRingStroke(dc, inner,
            Color.FromArgb(28, 222, 44, 230), size * 0.012d);
        DrawRingStroke(dc, inner,
            Color.FromArgb(95, 166, 91, 255), Math.Max(0.8d, size * 0.0023d));

        // Fine animated arcs circle the outside of the waveform.
        for (int i = 0; i < 5; i++)
        {
            double start = _phase * (i % 2 == 0 ? 0.12d : -0.095d) + i * Tau / 5d;
            DrawArc(dc, center, radius * (1.125d + i * 0.012d),
                start, 0.23d + (i % 2) * 0.08d,
                Palette[i % Palette.Length],
                Math.Max(0.9d, size * 0.0030d),
                (byte)(72 + 35 * (0.5d + 0.5d * Math.Sin(_phase + i))));
        }
    }

    private Geometry CreateWaveRing(Point center, double radius, double size, double beat, double offset)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            for (int i = 0; i <= RingSamples; i++)
            {
                double angle = Tau * i / RingSamples;
                double low = SpectrumAt(angle + offset * 0.18d);
                double high = SpectrumAt(angle * 1.43d + offset + 0.8d);
                double organic = Math.Sin(angle * 3d + _phase * 0.52d + offset) * size * 0.0032d
                    + Math.Sin(angle * 7d - _phase * 0.38d + offset) * size * 0.0018d;
                double audio = (low * 0.050d + high * 0.018d + beat * 0.028d) * size;
                double r = radius + organic + audio;
                Point point = new(
                    center.X + Math.Cos(angle) * r,
                    center.Y + Math.Sin(angle) * r);

                if (i == 0)
                    context.BeginFigure(point, false, true);
                else
                    context.LineTo(point, true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private static void DrawRingStroke(DrawingContext dc, Geometry geometry, Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), Math.Max(0.6d, thickness))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        dc.DrawGeometry(null, pen, geometry);
    }

    private static void DrawArc(
        DrawingContext dc, Point center, double radius, double start, double sweep,
        Color color, double thickness, byte alpha)
    {
        const int samples = 24;
        var path = new StreamGeometry();
        using (var context = path.Open())
        {
            for (int i = 0; i <= samples; i++)
            {
                double angle = start + sweep * i / samples;
                Point point = new(
                    center.X + Math.Cos(angle) * radius,
                    center.Y + Math.Sin(angle) * radius);
                if (i == 0)
                    context.BeginFigure(point, false, false);
                else
                    context.LineTo(point, true, false);
            }
        }

        var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        dc.DrawGeometry(null, pen, path);
    }

    private void DrawOrbitSparks(DrawingContext dc, Point center, double radius, double size)
    {
        for (int i = 0; i < 34; i++)
        {
            double baseAngle = Tau * i / 34d;
            double angle = baseAngle + _phase * (i % 2 == 0 ? 0.085d : -0.070d);
            double radialDrift = Math.Sin(_phase * 0.62d + i * 1.9d) * size * 0.004d;
            double r = radius * (1.19d + 0.075d * Math.Sin(_phase * 0.35d + i)) + radialDrift;
            Point point = new(
                center.X + Math.Cos(angle) * r,
                center.Y + Math.Sin(angle) * r);

            Color color = Palette[(i + 1) % Palette.Length];
            byte alpha = (byte)(22d + 64d *
                (0.5d + 0.5d * Math.Sin(_phase * 0.9d + i * 0.8d)));
            double dot = size * (0.0022d + (i % 4) * 0.00065d);

            if (i % 6 == 0)
                DrawGlow(dc, point, dot * 7d,
                    Color.FromArgb((byte)(alpha * 0.45d), color.R, color.G, color.B));

            dc.DrawEllipse(
                new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)),
                null, point, dot, dot);
        }
    }

    private void DrawMedallion(DrawingContext dc, Point center, double radius, double size, double beat)
    {
        double outer = radius * (1d + beat * 0.018d);
        DrawGlow(dc, center, outer * 1.30d,
            Color.FromArgb((byte)Math.Clamp(34d + beat * 58d, 34d, 88d), 151, 38, 255));

        dc.DrawEllipse(
            new RadialGradientBrush(Color.FromRgb(10, 8, 20), Color.FromRgb(1, 1, 5)),
            new Pen(new SolidColorBrush(Color.FromArgb(205, 122, 53, 205)),
                Math.Max(1.15d, size * 0.0042d)),
            center, outer, outer);

        dc.DrawEllipse(null,
            new Pen(new SolidColorBrush(Color.FromArgb(90, 116, 73, 255)),
                Math.Max(0.8d, size * 0.0022d)),
            center, outer * 0.93d, outer * 0.93d);

        dc.DrawEllipse(null,
            new Pen(new SolidColorBrush(Color.FromArgb(80, 214, 54, 225)),
                Math.Max(0.7d, size * 0.0017d)),
            center, outer * 0.84d, outer * 0.84d);

        double inner = outer * 0.77d;
        dc.DrawEllipse(
            new RadialGradientBrush(Color.FromRgb(7, 6, 15), Color.FromRgb(0, 0, 3)),
            new Pen(new SolidColorBrush(Color.FromArgb(145, 69, 51, 111)),
                Math.Max(0.8d, size * 0.0021d)),
            center, inner, inner);

        for (int i = 1; i <= 3; i++)
        {
            double r = inner * (0.48d + i * 0.13d);
            dc.DrawEllipse(null,
                new Pen(new SolidColorBrush(Color.FromArgb((byte)(13 + i * 9), 125, 79, 189)),
                    Math.Max(0.5d, size * 0.0010d)),
                center, r, r);
        }

        if (AppLogo is not null)
        {
            double logoSize = inner * 1.10d;
            dc.PushClip(new EllipseGeometry(center, inner * 0.82d, inner * 0.82d));
            dc.DrawImage(AppLogo, new Rect(
                center.X - logoSize * 0.5d,
                center.Y - logoSize * 0.5d,
                logoSize, logoSize));
            dc.Pop();
        }
        else
        {
            DrawCenterText(dc, "YB", center, inner * 0.58d,
                new SolidColorBrush(Color.FromRgb(226, 208, 255)));
        }

        // Tiny orbiting indicators, not cartoon flame/wing graphics.
        for (int i = 0; i < 4; i++)
        {
            double angle = _phase * (i % 2 == 0 ? 0.12d : -0.10d) + i * Tau / 4d;
            double r = inner * 0.95d;
            Point point = new(
                center.X + Math.Cos(angle) * r,
                center.Y + Math.Sin(angle) * r);
            Color color = Palette[i % Palette.Length];
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(170, color.R, color.G, color.B)),
                null, point, size * 0.004d, size * 0.004d);
        }
    }

    private static void DrawGlow(DrawingContext dc, Point center, double radius, Color color)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5d, 0.5d),
            GradientOrigin = new Point(0.5d, 0.5d),
            RadiusX = 0.5d,
            RadiusY = 0.5d
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(color.A, color.R, color.G, color.B), 0d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(color.A * 0.40d), color.R, color.G, color.B), 0.56d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1d));
        dc.DrawEllipse(brush, null, center, radius, radius);
    }

    private double SpectrumAt(double angle)
    {
        if (_levels.Length == 0)
            return 0d;

        double normalized = angle % Tau;
        if (normalized < 0d)
            normalized += Tau;

        double position = normalized / Tau * _levels.Length;
        int index0 = (int)position % _levels.Length;
        int index1 = (index0 + 1) % _levels.Length;
        double fraction = position - Math.Floor(position);

        return Math.Clamp(
            (_levels[index0] * (1d - fraction) + _levels[index1] * fraction) * 1.55d,
            0d, 1d);
    }

    private static void DrawCenterText(
        DrawingContext dc, string value, Point center, double size, Brush brush)
    {
        var text = new FormattedText(
            value,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                FontWeights.Bold, FontStretches.Normal),
            size,
            brush,
            1d);

        dc.DrawText(text, new Point(
            center.X - text.Width / 2d,
            center.Y - text.Height / 2d));
    }

    private static Particle[] CreateParticles()
    {
        var random = new Random(82417);
        var result = new Particle[260];

        for (int i = 0; i < result.Length; i++)
        {
            result[i] = new Particle(
                random.NextDouble(),
                random.NextDouble(),
                random.NextDouble() * Tau,
                0.22d + random.NextDouble() * 1.25d,
                0.00065d + random.NextDouble() * 0.0022d,
                0.18d + random.NextDouble() * 0.68d,
                0.55d + random.NextDouble() * 1.8d,
                (byte)(15 + random.Next(66)),
                Palette[random.Next(Palette.Length)]);
        }

        return result;
    }

    private static ImageSource? LoadLogo()
    {
        try
        {
            Uri uri = new(
                "pack://application:,,,/YouBexPlayer;component/Assets/AppIcon.ico",
                UriKind.Absolute);

            BitmapDecoder decoder = BitmapDecoder.Create(
                uri,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);

            BitmapFrame? frame = decoder.Frames
                .OrderByDescending(item => item.PixelWidth * item.PixelHeight)
                .FirstOrDefault();

            frame?.Freeze();
            return frame;
        }
        catch
        {
            return null;
        }
    }

    private readonly record struct Particle(
        double X,
        double Y,
        double Seed,
        double Speed,
        double Radius,
        double Drift,
        double Twinkle,
        byte Alpha,
        Color Color);
}
