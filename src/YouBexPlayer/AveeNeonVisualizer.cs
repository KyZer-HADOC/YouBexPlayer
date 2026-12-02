using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YouBexPlayer;

/// <summary>
/// Bass-reactive neon visualizer inspired by the supplied reference description:
/// dark stage, drifting dust, magenta spiky spectrum ring, flying glow blobs,
/// bass-triggered ear wings, speed streaks and subtle camera kick.
/// This is an original WPF recreation and does not contain Avee assets or code.
/// </summary>
public sealed class AveeNeonVisualizer : FrameworkElement
{
    private const double Tau = Math.PI * 2d;
    private const int RingSamples = 280;
    private const int MaxBlobs = 7;

    private static readonly Color Magenta = Color.FromRgb(232, 64, 255);
    private static readonly Color Violet = Color.FromRgb(140, 52, 255);
    private static readonly Color Pink = Color.FromRgb(255, 178, 255);
    private static readonly Brush[][] DustBrushes = CreateDustBrushes();
    private static readonly Dust[] DustField = CreateDust();
    private static readonly RadialGradientBrush MagentaBlob = CreateBlobBrush(Magenta);
    private static readonly RadialGradientBrush VioletBlob = CreateBlobBrush(Color.FromRgb(168, 70, 255));
    private static readonly RadialGradientBrush VignetteBrush = CreateVignette();
    private static readonly RadialGradientBrush DiscBrush = CreateDiscBrush();
    private static readonly ImageSource? Logo = LoadLogo();

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _rng = new(7);
    private readonly List<Blob> _blobs = new();

    private float[] _levels = new float[72];
    private double _lastTime;
    private double _time;
    private double _bass;
    private double _mid;
    private double _high;
    private double _bassSlow;
    private double _kick;
    private double _wing;
    private double _streak;
    private double _sinceBeat = 10d;
    private int _beatCount;

    /// <summary>0 = no flying blobs, 1 = reference-like, 1.6 = extra heavy.</summary>
    public double BlobIntensity { get; set; } = 1d;

    public void UpdateSpectrum(float[] levels, bool isPlaying)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastTime, 0.001d, 0.08d);
        _lastTime = now;

        _levels = levels is { Length: > 0 } ? levels : new float[72];
        _time += dt * (isPlaying ? 1d : 0.25d);

        double bass = Avg(0, 14);
        double mid = Avg(14, 42);
        double high = Avg(42, 72);
        if (!isPlaying)
            bass = mid = high = 0d;

        _bass = Follow(_bass, bass, dt, 30d, 7d);
        _mid = Follow(_mid, mid, dt, 22d, 6d);
        _high = Follow(_high, high, dt, 22d, 6d);

        _sinceBeat += dt;
        double threshold = _bassSlow * 1.22d + 0.05d;
        if (isPlaying && bass > threshold && _sinceBeat > 0.16d)
        {
            double strength = Math.Clamp((bass - _bassSlow) * 2.6d, 0.25d, 1d);
            _sinceBeat = 0d;
            _beatCount++;
            _kick = Math.Max(_kick, strength);
            _streak = Math.Max(_streak, strength);
            if (strength > 0.55d)
                _wing = Math.Max(_wing, strength);

            SpawnBlob(strength, false);
            if (strength > 0.6d)
                SpawnBlob(strength, false);
        }
        else if (isPlaying && _blobs.Count < 2 && _rng.NextDouble() < dt * 0.7d)
        {
            SpawnBlob(0.25d, true);
        }

        _bassSlow = Follow(_bassSlow, bass, dt, 1.6d, 1.6d);
        _kick *= Math.Exp(-dt * 7d);
        _wing *= Math.Exp(-dt * 3.2d);
        _streak *= Math.Exp(-dt * 4.5d);

        for (int i = _blobs.Count - 1; i >= 0; i--)
        {
            Blob blob = _blobs[i];
            blob.Age += dt;
            blob.X += blob.Vx * dt;
            blob.Y += blob.Vy * dt;
            if (blob.Age >= blob.Life)
                _blobs.RemoveAt(i);
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 20d || h < 20d) return;

        double size = Math.Min(w, h);
        Point center = new(w * 0.5d, h * 0.5d);
        double discRadius = size * 0.205d;

        dc.PushClip(new RectangleGeometry(new Rect(0d, 0d, w, h)));
        DrawBackground(dc, w, h, size, center);
        DrawDust(dc, w, h, size);

        double zoom = 1d + _kick * 0.035d;
        double shake = Math.Sin(_time * 47d) * _kick * 0.5d;
        var camera = new TransformGroup();
        camera.Children.Add(new ScaleTransform(zoom, zoom, center.X, center.Y));
        camera.Children.Add(new RotateTransform(shake, center.X, center.Y));
        dc.PushTransform(camera);

        DrawStreaks(dc, w, h, size);
        DrawBlobs(dc, false);
        DrawSpikeRing(dc, center, discRadius * 1.03d, size);
        DrawWings(dc, center, discRadius, size);
        DrawDisc(dc, center, discRadius, size);
        DrawBlobs(dc, true);

        dc.Pop();
        dc.Pop();
    }

    private void DrawBackground(DrawingContext dc, double w, double h, double size, Point center)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(2, 1, 6)), null, new Rect(0d, 0d, w, h));
        DrawGlow(dc, center, size * 0.72d, Alpha(Violet, 14d + _bass * 46d));
        DrawGlow(dc, center, size * 0.42d, Alpha(Magenta, 8d + _kick * 40d));
        dc.DrawRectangle(VignetteBrush, null, new Rect(0d, 0d, w, h));
    }

    private void DrawDust(DrawingContext dc, double w, double h, double size)
    {
        double lift = 1d + _high * 0.9d;
        foreach (Dust dust in DustField)
        {
            double x = dust.X + _time * dust.Speed * 0.004d;
            x -= Math.Floor(x);
            double y = dust.Y - _time * dust.Speed * 0.006d;
            y -= Math.Floor(y);
            double twinkle = 0.5d + 0.5d * Math.Sin(_time * (0.8d + dust.Speed) + dust.Seed);
            int level = Math.Clamp((int)(twinkle * 7.99d), 0, 7);
            double radius = size * dust.Radius * lift;
            dc.DrawEllipse(DustBrushes[dust.Color][level], null, new Point(x * w, y * h), radius, radius);
        }
    }

    private void DrawStreaks(DrawingContext dc, double w, double h, double size)
    {
        if (_streak < 0.03d) return;
        var pen = new Pen(new SolidColorBrush(Alpha(Color.FromRgb(170, 90, 255), _streak * 150d)),
            Math.Max(1d, size * 0.0022d))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        int seed = _beatCount * 17;
        for (int i = 0; i < 18; i++)
        {
            double x = Hash(i * 3 + 1 + seed) * w;
            double y = Hash(i * 3 + 2 + seed) * h;
            double len = size * (0.05d + Hash(i * 3 + 3 + seed) * 0.16d) * (0.4d + _streak);
            dc.DrawLine(pen, new Point(x, y), new Point(x - len * 0.9d, y + len * 0.42d));
        }
    }

    private void DrawBlobs(DrawingContext dc, bool front)
    {
        double intensity = Math.Clamp(BlobIntensity, 0d, 1.6d);
        if (intensity <= 0d) return;
        foreach (Blob blob in _blobs)
        {
            if (blob.Front != front) continue;
            double t = Math.Clamp(blob.Age / blob.Life, 0d, 1d);
            double alpha = Math.Clamp(Math.Pow(Math.Sin(Math.PI * t), 0.7d) * 0.92d * intensity, 0d, 0.95d);
            if (alpha < 0.02d) continue;
            double wobble = 1d + 0.12d * Math.Sin(_time * 5d + blob.Spin);
            var group = new TransformGroup();
            group.Children.Add(new RotateTransform(blob.Angle + Math.Sin(_time * 2d + blob.Spin) * 8d));
            group.Children.Add(new TranslateTransform(blob.X, blob.Y));
            dc.PushTransform(group);
            dc.PushOpacity(alpha);
            dc.DrawEllipse(blob.Violet ? VioletBlob : MagentaBlob, null,
                new Point(0d, 0d), blob.Rx * wobble, blob.Ry / wobble);
            dc.Pop();
            dc.Pop();
        }
    }

    private void DrawSpikeRing(DrawingContext dc, Point center, double radius, double size)
    {
        Geometry ring = CreateSpikeRing(center, radius, size);
        dc.DrawGeometry(new SolidColorBrush(Alpha(Magenta, 78d + _bass * 60d)), null, ring);
        DrawStroke(dc, ring, Alpha(Magenta, 38d + _bass * 40d), size * (0.030d + _bass * 0.02d));
        DrawStroke(dc, ring, Alpha(Color.FromRgb(214, 56, 255), 120d), size * 0.011d);
        DrawStroke(dc, ring, Alpha(Pink, 235d), Math.Max(1.2d, size * 0.0038d));
    }

    private Geometry CreateSpikeRing(Point center, double radius, double size)
    {
        double amp = size * 0.17d;
        int bandMax = (int)(_levels.Length * 0.85d);
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            for (int i = 0; i <= RingSamples; i++)
            {
                double t = (double)i / RingSamples;
                double angle = t * Tau - Math.PI / 2d;
                double m = t < 0.5d ? t * 2d : (1d - t) * 2d;
                double sides = 1d - Math.Abs(2d * m - 1d);
                double level = LevelAt(sides * bandMax);
                double tooth = 0.45d + 0.55d * Math.Pow(Math.Abs(Math.Sin(m * Math.PI * 14d)), 2d);
                double spike = Math.Pow(level, 1.5d) * tooth * amp;
                double r = radius + spike + _kick * size * 0.012d;
                Point p = new(center.X + Math.Cos(angle) * r, center.Y + Math.Sin(angle) * r);
                if (i == 0) ctx.BeginFigure(p, true, true);
                else ctx.LineTo(p, true, false);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    private void DrawWings(DrawingContext dc, Point c, double discRadius, double size)
    {
        double env = Math.Clamp(_wing, 0d, 1d);
        if (env < 0.04d) return;
        double len = size * (0.10d + 0.40d * env);
        double a = 255d * Math.Min(1d, env * 1.4d);
        for (int side = -1; side <= 1; side += 2)
        {
            Point start = new(c.X + side * discRadius * 0.10d, c.Y - discRadius * 0.97d);
            Point tip = new(start.X + side * len * 0.55d, start.Y - len);
            Point ctrl = new(start.X + side * len * 0.06d, start.Y - len * 0.62d);
            Geometry outer = ArmGeometry(start, ctrl, tip);
            DrawStroke(dc, outer, Alpha(Magenta, a * 0.28d), size * (0.010d + 0.060d * env));
            DrawStroke(dc, outer, Alpha(Color.FromRgb(214, 56, 255), a * 0.85d), size * (0.008d + 0.026d * env));
            double inset = size * 0.045d;
            Geometry inner = ArmGeometry(
                new Point(start.X - side * inset, start.Y - size * 0.01d),
                new Point(ctrl.X - side * inset, ctrl.Y),
                new Point(tip.X - side * inset * 1.1d, tip.Y + len * 0.12d));
            DrawStroke(dc, inner, Alpha(Pink, a * 0.9d), Math.Max(1.2d, size * 0.006d * env + 1d));
        }
    }

    private void DrawDisc(DrawingContext dc, Point c, double radius, double size)
    {
        double r = radius * (1d + _kick * 0.05d + _bass * 0.015d);
        DrawGlow(dc, c, r * 1.35d, Alpha(Violet, 30d + _bass * 70d));
        dc.DrawEllipse(DiscBrush, new Pen(new SolidColorBrush(Alpha(Violet, 175d)), Math.Max(1.2d, size * 0.004d)), c, r, r);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Alpha(Magenta, 70d + _bass * 90d)), Math.Max(0.8d, size * 0.0022d)), c, r * 0.94d, r * 0.94d);

        if (Logo is not null)
        {
            double logoSize = r * 1.45d;
            dc.PushClip(new EllipseGeometry(c, r * 0.88d, r * 0.88d));
            dc.PushOpacity(0.40d + _bass * 0.30d);
            dc.DrawImage(Logo, new Rect(c.X - logoSize * 0.5d, c.Y - logoSize * 0.5d, logoSize, logoSize));
            dc.Pop();
            dc.DrawEllipse(new SolidColorBrush(Alpha(Violet, 38d)), null, c, r * 0.88d, r * 0.88d);
            dc.Pop();
        }
        else
        {
            var text = new FormattedText("YB", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                r * 0.8d, new SolidColorBrush(Alpha(Pink, 150d)), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point(c.X - text.Width / 2d, c.Y - text.Height / 2d));
        }
    }

    private void SpawnBlob(double strength, bool small)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 40d || h < 40d || _blobs.Count >= MaxBlobs) return;
        double size = Math.Min(w, h);
        double sx, sy;
        switch (_rng.Next(4))
        {
            case 0: sx = -0.12d * w; sy = _rng.NextDouble() * h; break;
            case 1: sx = 1.12d * w; sy = _rng.NextDouble() * h; break;
            case 2: sx = _rng.NextDouble() * w; sy = -0.12d * h; break;
            default: sx = _rng.NextDouble() * w; sy = 1.12d * h; break;
        }
        double tx = w * (0.5d + (_rng.NextDouble() - 0.5d) * 0.5d);
        double ty = h * (0.5d + (_rng.NextDouble() - 0.5d) * 0.5d);
        double dx = tx - sx, dy = ty - sy;
        double dist = Math.Max(1d, Math.Sqrt(dx * dx + dy * dy));
        double life = 0.85d + _rng.NextDouble() * 0.6d;
        double speed = dist / (life * 0.55d) * (small ? 0.8d : 1d);
        double rx = size * ((small ? 0.09d : 0.15d) + strength * 0.14d + _rng.NextDouble() * 0.07d);
        _blobs.Add(new Blob
        {
            X = sx, Y = sy, Vx = dx / dist * speed, Vy = dy / dist * speed,
            Rx = rx, Ry = rx * (0.38d + _rng.NextDouble() * 0.25d),
            Angle = Math.Atan2(dy, dx) * 180d / Math.PI, Life = life,
            Spin = _rng.NextDouble() * Tau, Violet = _rng.NextDouble() < 0.3d,
            Front = _rng.NextDouble() < 0.5d
        });
    }

    private double Avg(int from, int to)
    {
        int end = Math.Min(to, _levels.Length);
        if (end <= from) return 0d;
        double sum = 0d;
        for (int i = from; i < end; i++) sum += Math.Clamp(_levels[i], 0f, 1f);
        return sum / (end - from);
    }

    private double LevelAt(double band)
    {
        int n = _levels.Length;
        if (n == 0) return 0d;
        band = Math.Clamp(band, 0d, n - 1);
        int i0 = (int)band, i1 = Math.Min(n - 1, i0 + 1);
        double f = band - i0;
        return Math.Clamp(_levels[i0] * (1d - f) + _levels[i1] * f, 0d, 1d);
    }

    private static double Follow(double current, double target, double dt, double attack, double release)
    {
        double rate = target > current ? attack : release;
        return current + (target - current) * (1d - Math.Exp(-dt * rate));
    }

    private static double Hash(int n)
    {
        double s = Math.Sin(n * 12.9898d) * 43758.5453d;
        return s - Math.Floor(s);
    }

    private static Color Alpha(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Clamp(alpha, 0d, 255d), color.R, color.G, color.B);

    private static Geometry ArmGeometry(Point start, Point control, Point tip)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.QuadraticBezierTo(control, tip, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static void DrawStroke(DrawingContext dc, Geometry geometry, Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), Math.Max(0.6d, thickness))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(null, pen, geometry);
    }

    private static void DrawGlow(DrawingContext dc, Point center, double radius, Color color)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5d, 0.5d), GradientOrigin = new Point(0.5d, 0.5d),
            RadiusX = 0.5d, RadiusY = 0.5d
        };
        brush.GradientStops.Add(new GradientStop(color, 0d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(color.A * 0.40d), color.R, color.G, color.B), 0.56d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1d));
        dc.DrawEllipse(brush, null, center, radius, radius);
    }

    private static RadialGradientBrush CreateBlobBrush(Color c)
    {
        var brush = new RadialGradientBrush
        { Center = new Point(0.5d, 0.5d), GradientOrigin = new Point(0.5d, 0.5d), RadiusX = 0.5d, RadiusY = 0.5d };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(205, c.R, c.G, c.B), 0.45d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(70, c.R, c.G, c.B), 0.75d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1d));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateVignette()
    {
        var brush = new RadialGradientBrush
        { Center = new Point(0.5d, 0.5d), GradientOrigin = new Point(0.5d, 0.5d), RadiusX = 0.72d, RadiusY = 0.90d };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.30d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(205, 0, 0, 3), 1d));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateDiscBrush()
    {
        var brush = new RadialGradientBrush(Color.FromRgb(8, 4, 18), Color.FromRgb(1, 0, 4));
        brush.Freeze();
        return brush;
    }

    private static Brush[][] CreateDustBrushes()
    {
        Color[] colors = { Color.FromRgb(96, 110, 255), Color.FromRgb(150, 70, 255), Color.FromRgb(190, 90, 255) };
        var result = new Brush[colors.Length][];
        for (int c = 0; c < colors.Length; c++)
        {
            result[c] = new Brush[8];
            for (int level = 0; level < 8; level++)
            {
                var brush = new SolidColorBrush(Color.FromArgb((byte)(20 + level * 20), colors[c].R, colors[c].G, colors[c].B));
                brush.Freeze();
                result[c][level] = brush;
            }
        }
        return result;
    }

    private static Dust[] CreateDust()
    {
        var random = new Random(4151);
        var result = new Dust[240];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = new Dust(random.NextDouble(), random.NextDouble(), random.NextDouble() * Tau,
                0.2d + random.NextDouble() * 1.3d, 0.0009d + random.NextDouble() * 0.0016d, random.Next(3));
        }
        return result;
    }

    private static ImageSource? LoadLogo()
    {
        try
        {
            Uri uri = new("pack://application:,,,/YouBexPlayer;component/Assets/AppIcon.ico", UriKind.Absolute);
            BitmapDecoder decoder = BitmapDecoder.Create(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapFrame? frame = decoder.Frames.OrderByDescending(item => item.PixelWidth * item.PixelHeight).FirstOrDefault();
            frame?.Freeze();
            return frame;
        }
        catch { return null; }
    }

    private sealed class Blob
    {
        public double X, Y, Vx, Vy, Rx, Ry, Angle, Age, Life, Spin;
        public bool Violet, Front;
    }

    private readonly record struct Dust(double X, double Y, double Seed, double Speed, double Radius, int Color);
}
