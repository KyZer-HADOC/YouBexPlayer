using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YouBexPlayer;

/// <summary>
/// Audio-reactive neon energy visualizer based on the supplied video:
/// a dark circular logo medallion, flowing plasma bands, coloured glow rings,
/// plus a deep-space box background with particles and moving light trails.
/// </summary>
public sealed class CircularVisualizer : FrameworkElement
{
    private const double Tau = Math.PI * 2d;
    private const int RingSamples = 200;

    private static readonly Color[] Palette =
    {
        Color.FromRgb(178, 48, 255), Color.FromRgb(255, 47, 208),
        Color.FromRgb(77, 105, 255), Color.FromRgb(46, 220, 255),
        Color.FromRgb(225, 82, 255), Color.FromRgb(116, 73, 255)
    };

    private static readonly Particle[] Stars = CreateStars();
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
        int count = Math.Min(18, _levels.Length);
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

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 20d || h < 20d) return;

        double size = Math.Min(w, h);
        Point c = new(w * 0.5d, h * 0.5d);
        double ring = size * 0.325d;
        double disc = size * 0.225d;
        double beat = _playing ? _energy : 0.018d;

        DrawBackground(dc, w, h, size);
        DrawEdgeTrails(dc, w, h, size);
        DrawAura(dc, c, ring, size, beat);
        DrawRings(dc, c, ring, size, beat);
        DrawPlasmaBands(dc, c, ring, size, beat);
        DrawFlames(dc, c, ring, size, beat);
        DrawMedallion(dc, c, disc, size, beat);
        DrawOrbitDust(dc, c, ring, size);
    }

    private void DrawBackground(DrawingContext dc, double w, double h, double size)
    {
        var bg = new LinearGradientBrush
        {
            StartPoint = new Point(0d, 0d),
            EndPoint = new Point(1d, 1d)
        };
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(2, 3, 12), 0d));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(10, 5, 27), 0.38d));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(4, 8, 23), 0.72d));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(3, 2, 11), 1d));
        dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));

        Glow(dc, new Point(w * 0.13d, h * 0.16d), size * 0.62d, Color.FromArgb(55, 91, 60, 255));
        Glow(dc, new Point(w * 0.88d, h * 0.72d), size * 0.58d, Color.FromArgb(42, 15, 175, 255));
        Glow(dc, new Point(w * 0.52d, h * 0.96d), size * 0.54d, Color.FromArgb(39, 245, 35, 195));

        var shade = new RadialGradientBrush
        {
            Center = new Point(0.5d, 0.5d),
            GradientOrigin = new Point(0.5d, 0.5d),
            RadiusX = 0.76d,
            RadiusY = 0.88d
        };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.22d));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(38, 0, 0, 10), 0.72d));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(180, 0, 0, 9), 1d));
        dc.DrawRectangle(shade, null, new Rect(0, 0, w, h));

        foreach (Particle p in Stars)
        {
            double x = (p.X + _phase * p.Speed * 0.018d) % 1d;
            if (x < 0d) x += 1d;
            double y = p.Y + Math.Sin(_phase * 0.4d + p.Seed) * 0.006d;
            y -= Math.Floor(y);
            double twinkle = 0.3d + 0.7d * (0.5d + 0.5d * Math.Sin(_phase * p.Twinkle + p.Seed));
            byte alpha = (byte)Math.Clamp(p.Alpha * twinkle, 8d, 175d);
            double r = size * p.Radius;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, p.Color.R, p.Color.G, p.Color.B)),
                null, new Point(x * w, y * h), r, r);
        }
    }

    private void DrawEdgeTrails(DrawingContext dc, double w, double h, double size)
    {
        double a = Math.Sin(_phase * 0.72d);
        double b = Math.Cos(_phase * 0.58d);
        double d = Math.Sin(_phase * 0.43d + 1.4d);
        double thick = size * (0.035d + _energy * 0.05d);

        CubicGlow(dc,
            new Point(-w * 0.08d, h * (0.20d + a * 0.05d)),
            new Point(w * 0.12d, h * (0.01d + b * 0.05d)),
            new Point(w * 0.28d, h * (0.36d + d * 0.08d)),
            new Point(w * 0.54d, h * (0.12d + a * 0.07d)),
            Palette[1], Palette[0], thick);

        CubicGlow(dc,
            new Point(w * 0.53d, h * (0.88d + b * 0.05d)),
            new Point(w * 0.70d, h * (0.58d + a * 0.08d)),
            new Point(w * 0.88d, h * (1.02d + d * 0.04d)),
            new Point(w * 1.08d, h * (0.78d + b * 0.08d)),
            Palette[3], Palette[2], thick * 1.05d);

        CubicGlow(dc,
            new Point(w * (0.92d + a * 0.04d), h * 0.15d),
            new Point(w * (0.70d + b * 0.06d), h * 0.30d),
            new Point(w * (0.95d + d * 0.05d), h * 0.49d),
            new Point(w * 1.08d, h * 0.60d),
            Palette[0], Palette[4], thick * 0.62d);

        CubicGlow(dc,
            new Point(-w * 0.06d, h * 0.79d),
            new Point(w * 0.13d, h * (0.57d + b * 0.06d)),
            new Point(w * 0.18d, h * (0.98d + a * 0.04d)),
            new Point(w * 0.40d, h * 1.08d),
            Palette[2], Palette[1], thick * 0.60d);
    }

    private static void CubicGlow(
        DrawingContext dc, Point p0, Point p1, Point p2, Point p3,
        Color first, Color second, double thickness)
    {
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            ctx.BeginFigure(p0, false, false);
            ctx.BezierTo(p1, p2, p3, true, false);
        }

        dc.DrawGeometry(null,
            new Pen(new SolidColorBrush(Color.FromArgb(24, second.R, second.G, second.B)), thickness * 3.2d), path);
        dc.DrawGeometry(null,
            new Pen(new SolidColorBrush(Color.FromArgb(54, first.R, first.G, first.B)), thickness * 1.7d), path);
        var core = new LinearGradientBrush(first, second, 18d) { Opacity = 0.56d };
        dc.DrawGeometry(null, new Pen(core, Math.Max(1d, thickness * 0.55d))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        }, path);
    }

    private void DrawAura(DrawingContext dc, Point c, double radius, double size, double beat)
    {
        var aura = new RadialGradientBrush
        {
            Center = new Point(0.5d, 0.5d),
            GradientOrigin = new Point(0.5d, 0.5d),
            RadiusX = 0.5d,
            RadiusY = 0.5d
        };
        aura.GradientStops.Add(new GradientStop(Color.FromArgb(0, 180, 30, 255), 0d));
        aura.GradientStops.Add(new GradientStop(Color.FromArgb(20, 154, 45, 255), 0.54d));
        aura.GradientStops.Add(new GradientStop(Color.FromArgb(33, 225, 35, 206), 0.74d));
        aura.GradientStops.Add(new GradientStop(Color.FromArgb(0, 48, 183, 255), 1d));
        dc.DrawEllipse(aura, null, c, radius * (1.58d + beat * 0.15d), radius * (1.58d + beat * 0.15d));
        Glow(dc, c, radius * 1.28d,
            Color.FromArgb((byte)Math.Clamp(44d + beat * 70d, 44d, 115d), 192, 39, 255));
    }

    private void DrawRings(DrawingContext dc, Point c, double radius, double size, double beat)
    {
        Geometry wave = WavePath(c, radius, size, beat, 0d);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(30, 174, 37, 255)), size * 0.085d), wave);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(42, 255, 48, 218)), size * 0.043d), wave);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(115, 88, 105, 255)), size * 0.014d), wave);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(220, 239, 76, 255)), Math.Max(1.6d, size * 0.006d)), wave);

        Geometry inner = WavePath(c, radius * 0.91d, size, beat * 0.45d, 1.1d);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(52, 69, 126, 255)), size * 0.022d), inner);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(115, 185, 68, 255)), Math.Max(1d, size * 0.003d)), inner);

        Geometry outer = WavePath(c, radius * 1.16d, size, beat * 0.7d, 2.4d);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(34, 34, 173, 255)), size * 0.031d), outer);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(85, 54, 199, 255)), Math.Max(1d, size * 0.0025d)), outer);
    }

    private Geometry WavePath(Point c, double radius, double size, double beat, double offset)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            for (int i = 0; i <= RingSamples; i++)
            {
                double angle = Tau * i / RingSamples;
                double level = SpectrumAt(angle + offset * 0.21d);
                double bass = SpectrumAt(angle * 0.72d + offset + 1.4d);
                double wobble = Math.Sin(angle * 3d + _phase * 0.72d + offset) * 0.012d
                              + Math.Sin(angle * 7d - _phase * 0.46d + offset) * 0.006d;
                double r = radius + wobble * size
                         + (level * 0.060d + bass * 0.028d + beat * 0.10d) * size;
                Point point = new(c.X + Math.Cos(angle) * r, c.Y + Math.Sin(angle) * r);
                if (i == 0) ctx.BeginFigure(point, false, false);
                else ctx.LineTo(point, true, false);
            }
        }
        return geometry;
    }

    private void DrawPlasmaBands(DrawingContext dc, Point c, double radius, double size, double beat)
    {
        Band(dc, c, radius * 1.08d, -2.82d + _phase * 0.52d, 1.42d,
            size * (0.050d + beat * 0.105d), size, 0.9d, Palette[1], Palette[0]);
        Band(dc, c, radius * 1.12d, -0.48d - _phase * 0.37d, 1.36d,
            size * (0.038d + beat * 0.085d), size, 1.7d, Palette[3], Palette[2]);
        Band(dc, c, radius * 1.035d, 1.20d + _phase * 0.31d, 1.24d,
            size * (0.046d + beat * 0.092d), size, 2.8d, Palette[4], Palette[1]);
        Band(dc, c, radius * 1.10d, 2.88d - _phase * 0.43d, 1.18d,
            size * (0.034d + beat * 0.078d), size, 3.6d, Palette[2], Palette[0]);
        Band(dc, c, radius * 1.25d, 4.18d + _phase * 0.26d, 0.82d,
            size * (0.025d + beat * 0.070d), size, 4.5d, Palette[0], Palette[3]);
    }

    private void Band(
        DrawingContext dc, Point c, double baseR, double start, double sweep,
        double width, double size, double offset, Color first, Color second)
    {
        const int n = 64;
        var outside = new Point[n + 1];
        var inside = new Point[n + 1];

        for (int i = 0; i <= n; i++)
        {
            double t = (double)i / n;
            double angle = start + sweep * t;
            double level = SpectrumAt(angle * 1.25d + offset);
            double envelope = Math.Pow(Math.Sin(Math.PI * t), 0.62d);
            double wave = Math.Sin(angle * 2.7d + _phase * 0.94d + offset) * size * 0.022d;
            double r = baseR + wave + level * size * 0.085d;
            double half = width * envelope * (0.65d + level * 0.8d) * 0.5d;
            outside[i] = new Point(c.X + Math.Cos(angle) * (r + half), c.Y + Math.Sin(angle) * (r + half));
            inside[i] = new Point(c.X + Math.Cos(angle) * (r - half), c.Y + Math.Sin(angle) * (r - half));
        }

        var shape = new StreamGeometry();
        using (var ctx = shape.Open())
        {
            ctx.BeginFigure(outside[0], true, true);
            for (int i = 1; i < outside.Length; i++) ctx.LineTo(outside[i], true, true);
            for (int i = inside.Length - 1; i >= 0; i--) ctx.LineTo(inside[i], true, true);
        }

        var glow = new LinearGradientBrush(
            Color.FromArgb(38, second.R, second.G, second.B),
            Color.FromArgb(42, first.R, first.G, first.B), 25d);
        dc.DrawGeometry(glow, null, shape);
        dc.DrawGeometry(new LinearGradientBrush(first, second, 25d) { Opacity = 0.90d }, null, shape);
        dc.DrawGeometry(null,
            new Pen(new SolidColorBrush(Color.FromArgb(195, 242, 225, 255)), Math.Max(1d, size * 0.0035d)), shape);
    }

    private void DrawFlames(DrawingContext dc, Point c, double radius, double size, double beat)
    {
        for (int i = 0; i < 7; i++)
        {
            double angle = Tau * i / 7d + _phase * (i % 2 == 0 ? 0.22d : -0.17d);
            double level = SpectrumAt(angle * 1.8d + i);
            double reach = size * (0.055d + level * 0.075d + beat * 0.08d);
            double r = radius * 1.12d;
            double side = i % 2 == 0 ? 1d : -1d;
            Point from = new(c.X + Math.Cos(angle) * r, c.Y + Math.Sin(angle) * r);
            Point cp1 = new(c.X + Math.Cos(angle + side * 0.23d) * (r + reach * 0.38d),
                c.Y + Math.Sin(angle + side * 0.23d) * (r + reach * 0.38d));
            Point cp2 = new(c.X + Math.Cos(angle - side * 0.16d) * (r + reach * 0.92d),
                c.Y + Math.Sin(angle - side * 0.16d) * (r + reach * 0.92d));
            double endAngle = angle + Math.Sin(_phase + i) * 0.08d;
            Point to = new(c.X + Math.Cos(endAngle) * (r + reach), c.Y + Math.Sin(endAngle) * (r + reach));
            CubicGlow(dc, from, cp1, cp2, to, Palette[i % Palette.Length],
                Palette[(i + 2) % Palette.Length], size * (0.018d + beat * 0.030d));
        }
    }

    private void DrawMedallion(DrawingContext dc, Point c, double radius, double size, double beat)
    {
        double outer = radius * (1d + beat * 0.025d);
        Glow(dc, c, outer * 1.32d,
            Color.FromArgb((byte)Math.Clamp(45d + beat * 85d, 45d, 120d), 189, 40, 255));

        dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(19, 11, 38), Color.FromRgb(2, 2, 10)),
            new Pen(new SolidColorBrush(Color.FromArgb(205, 160, 67, 255)), size * 0.006d), c, outer, outer);
        dc.DrawEllipse(null,
            new Pen(new SolidColorBrush(Color.FromArgb(110, 40, 210, 255)), Math.Max(1d, size * 0.003d)),
            c, outer * 0.92d, outer * 0.92d);
        dc.DrawEllipse(null,
            new Pen(new SolidColorBrush(Color.FromArgb(115, 239, 53, 218)), Math.Max(1d, size * 0.0025d)),
            c, outer * 0.84d, outer * 0.84d);

        double inner = outer * 0.77d;
        dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(16, 12, 35), Color.FromRgb(1, 2, 9)),
            new Pen(new SolidColorBrush(Color.FromArgb(155, 108, 78, 196)), Math.Max(1d, size * 0.0025d)),
            c, inner, inner);

        for (int i = 1; i <= 4; i++)
        {
            double r = inner * (0.40d + i * 0.115d);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(18 + i * 6), 131, 82, 220)),
                Math.Max(0.55d, size * 0.0012d)), c, r, r);
        }

        if (AppLogo is not null)
        {
            double logoSize = inner * 1.10d;
            dc.PushClip(new EllipseGeometry(c, inner * 0.83d, inner * 0.83d));
            dc.DrawImage(AppLogo, new Rect(c.X - logoSize * 0.5d, c.Y - logoSize * 0.5d, logoSize, logoSize));
            dc.Pop();
        }
        else
        {
            CenterText(dc, "YB", c, inner * 0.58d, FontWeights.Bold,
                new SolidColorBrush(Color.FromRgb(239, 218, 255)));
            CenterText(dc, "YOUBEX PLAYER", new Point(c.X, c.Y + inner * 0.44d),
                inner * 0.085d, FontWeights.SemiBold,
                new SolidColorBrush(Color.FromRgb(226, 106, 255)));
        }

        dc.DrawEllipse(null,
            new Pen(new SolidColorBrush(Color.FromArgb(180, 221, 82, 255)), Math.Max(1.2d, size * 0.003d)),
            c, inner * 0.91d, inner * 0.91d);

        for (int i = 0; i < 5; i++)
        {
            double a = _phase * (i % 2 == 0 ? 0.14d : -0.11d) + i * Tau / 5d;
            double r = inner * 0.96d;
            Point p = new(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r);
            dc.DrawEllipse(new SolidColorBrush(Palette[i % Palette.Length]), null, p,
                size * 0.006d, size * 0.006d);
        }
    }

    private void DrawOrbitDust(DrawingContext dc, Point c, double radius, double size)
    {
        for (int i = 0; i < 28; i++)
        {
            double a = Tau * i / 28d + _phase * (i % 2 == 0 ? 0.12d : -0.10d);
            double r = radius * (1.36d + 0.11d * Math.Sin(_phase * 0.8d + i));
            Point p = new(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r);
            Color color = Palette[(i + 2) % Palette.Length];
            byte alpha = (byte)(40d + 70d * (0.5d + 0.5d * Math.Sin(_phase + i)));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)),
                null, p, size * 0.003d, size * 0.003d);
        }
    }

    private void Glow(DrawingContext dc, Point c, double radius, Color color)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5d, 0.5d),
            GradientOrigin = new Point(0.5d, 0.5d),
            RadiusX = 0.5d,
            RadiusY = 0.5d
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(color.A, color.R, color.G, color.B), 0d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(color.A * 0.45d), color.R, color.G, color.B), 0.58d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1d));
        dc.DrawEllipse(brush, null, c, radius, radius);
    }

    private double SpectrumAt(double angle)
    {
        if (_levels.Length == 0) return 0d;
        double a = angle % Tau;
        if (a < 0d) a += Tau;
        double p = a / Tau * _levels.Length;
        int i0 = (int)p % _levels.Length;
        int i1 = (i0 + 1) % _levels.Length;
        double t = p - Math.Floor(p);
        return Math.Clamp((_levels[i0] * (1d - t) + _levels[i1] * t) * 1.55d, 0d, 1d);
    }

    private static void CenterText(
        DrawingContext dc, string value, Point center, double size, FontWeight weight, Brush brush)
    {
        var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            size, brush, 1d);
        dc.DrawText(text, new Point(center.X - text.Width / 2d, center.Y - text.Height / 2d));
    }

    private static Particle[] CreateStars()
    {
        var random = new Random(82417);
        var result = new Particle[190];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = new Particle(random.NextDouble(), random.NextDouble(),
                random.NextDouble() * Tau,
                0.15d + random.NextDouble() * 1.1d,
                0.0010d + random.NextDouble() * 0.0034d,
                0.7d + random.NextDouble() * 2.4d,
                (byte)(22 + random.Next(78)),
                Palette[random.Next(Palette.Length)]);
        }
        return result;
    }

    private static ImageSource? LoadLogo()
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri("pack://application:,,,/YouBexPlayer;component/Assets/AppIcon.ico", UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch { return null; }
    }

    private readonly record struct Particle(
        double X, double Y, double Seed, double Speed, double Radius, double Twinkle, byte Alpha, Color Color);
}
