using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YouBexPlayer;

/// <summary>
/// Avee-style neon stage for YouBex Player.
///
/// Runs on its own render loop (CompositionTarget.Rendering). Each frame it asks the
/// <see cref="AudioSpectrumAnalyzer"/> what is playing at the main player's media time
/// (minus a user-tunable visual delay), so the picture follows the speakers instead of
/// the decoder. Kick / snare / hi-hat onsets trigger zoom + shake, flying shards,
/// shock rings, a spiky bass star, dust speed-ups and sparkles.
///
/// Controls: click the stage to change the colour theme. VisualDelayMs fine-tunes sync.
/// </summary>
public sealed class AveeNeonVisualizer : FrameworkElement
{
    private const double Tau = Math.PI * 2d;
    private const int RingSamples = 280;
    private const int MaxShards = 9;

    // ------------------------------------------------------------------ themes
    private sealed class Theme
    {
        public required string Name;
        public required Color Hot, Main, Deep;
        public required Color[] Dust;
        public LinearGradientBrush ShardFill = null!;
        public LinearGradientBrush BarFill = null!;
        public RadialGradientBrush[] Bokeh = null!;

        public void Build()
        {
            ShardFill = new LinearGradientBrush { StartPoint = new Point(0d, 0.5d), EndPoint = new Point(1d, 0.5d) };
            ShardFill.GradientStops.Add(new GradientStop(Color.FromArgb(0, Deep.R, Deep.G, Deep.B), 0d));
            ShardFill.GradientStops.Add(new GradientStop(Color.FromArgb(217, Deep.R, Deep.G, Deep.B), 0.22d));
            ShardFill.GradientStops.Add(new GradientStop(Main, 0.45d));
            ShardFill.GradientStops.Add(new GradientStop(Main, 0.62d));
            ShardFill.GradientStops.Add(new GradientStop(Color.FromArgb(230, Hot.R, Hot.G, Hot.B), 0.82d));
            ShardFill.GradientStops.Add(new GradientStop(Color.FromArgb(77, Main.R, Main.G, Main.B), 1d));
            ShardFill.Freeze();

            BarFill = new LinearGradientBrush { StartPoint = new Point(0d, 1d), EndPoint = new Point(0d, 0d) };
            BarFill.GradientStops.Add(new GradientStop(Color.FromArgb(70, Deep.R, Deep.G, Deep.B), 0d));
            BarFill.GradientStops.Add(new GradientStop(Color.FromArgb(150, Main.R, Main.G, Main.B), 1d));
            BarFill.Freeze();

            Bokeh = new RadialGradientBrush[Dust.Length];
            for (int i = 0; i < Dust.Length; i++)
            {
                Color c = Dust[i];
                var brush = new RadialGradientBrush
                {
                    Center = new Point(0.5d, 0.5d),
                    GradientOrigin = new Point(0.5d, 0.5d),
                    RadiusX = 0.5d,
                    RadiusY = 0.5d
                };
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(153, c.R, c.G, c.B), 0d));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0.55d));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(51, c.R, c.G, c.B), 0.9d));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1d));
                brush.Freeze();
                Bokeh[i] = brush;
            }
        }
    }

    private static readonly Theme[] Themes = CreateThemes();

    private static Theme[] CreateThemes()
    {
        static Theme Make(string name, Color hot, Color main, Color deep, params Color[] dust)
        {
            var t = new Theme { Name = name, Hot = hot, Main = main, Deep = deep, Dust = dust };
            t.Build();
            return t;
        }

        return new[]
        {
            Make("NEON MAGENTA", Color.FromRgb(255, 170, 255), Color.FromRgb(226, 60, 255), Color.FromRgb(150, 36, 236),
                Color.FromRgb(96, 110, 255), Color.FromRgb(150, 70, 255), Color.FromRgb(190, 90, 255)),
            Make("ICE BLUE", Color.FromRgb(190, 245, 255), Color.FromRgb(60, 190, 255), Color.FromRgb(40, 90, 240),
                Color.FromRgb(90, 160, 255), Color.FromRgb(80, 120, 255), Color.FromRgb(120, 220, 255)),
            Make("CRIMSON", Color.FromRgb(255, 190, 170), Color.FromRgb(255, 60, 70), Color.FromRgb(190, 20, 60),
                Color.FromRgb(255, 110, 90), Color.FromRgb(255, 70, 110), Color.FromRgb(255, 150, 90)),
            Make("TOXIC GREEN", Color.FromRgb(210, 255, 190), Color.FromRgb(70, 255, 130), Color.FromRgb(20, 170, 120),
                Color.FromRgb(100, 255, 160), Color.FromRgb(60, 220, 200), Color.FromRgb(160, 255, 120)),
            Make("SUNSET", Color.FromRgb(255, 230, 170), Color.FromRgb(255, 150, 50), Color.FromRgb(230, 60, 90),
                Color.FromRgb(255, 170, 80), Color.FromRgb(255, 100, 120), Color.FromRgb(255, 210, 110))
        };
    }

    private static readonly RadialGradientBrush VignetteBrush = CreateVignette();
    private static readonly RadialGradientBrush DiscBrush = CreateDiscBrush();
    private static readonly SolidColorBrush BaseBrush = Frozen(new SolidColorBrush(Color.FromRgb(2, 1, 6)));
    private static readonly SolidColorBrush BlackBrush = Frozen(new SolidColorBrush(Colors.Black));
    private static readonly Dust[] DustField = CreateDust();
    private static readonly Bokeh[] BokehField = CreateBokeh();
    private static readonly ImageSource? Logo = LoadLogo();

    // ------------------------------------------------------------------ state
    private sealed class Shard
    {
        public double X, Y, Vx, Vy, L, Wd, Angle, Age, Life, Spin;
        public bool Front;
        public Geometry Geometry = null!;
    }

    private sealed class Shock
    {
        public double T, Strength;
    }

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _rng = new(7);
    private readonly List<Shard> _shards = new();
    private readonly List<Shock> _shocks = new();
    private readonly float[] _levelsRaw = new float[AudioSpectrumAnalyzer.BandCount];
    private readonly double[] _levels = new double[AudioSpectrumAnalyzer.BandCount];

    private AudioSpectrumAnalyzer? _analyzer;
    private Func<long>? _mediaTimeMs;
    private Func<bool>? _isPlaying;
    private Func<double>? _rate;

    private double _lastStamp;
    private double _time;
    private double _fade;
    private double _clockMs;
    private double _lastPlayerMs = -1d;
    private double _prevQueryMs = -1d;
    private double _bass, _mid, _high;
    private double _kick, _snare, _hat, _spike;
    private bool _hasAudio;

    private Pen?[,,] _dustPens = new Pen?[3, 16, 3];
    private Theme? _dustPenTheme;
    private double _dustPenSize;
    private int _themeIndex;
    private int _visualDelayMs = 70;
    private double _toastUntil;
    private string _timerText = "";
    private FormattedText? _timerFormatted;
    private FormattedText? _toastFormatted;

    public bool ShowBars { get; set; } = true;

    /// <summary>0 = no flying shards, 1 = default, up to 1.6.</summary>
    public double BlobIntensity { get; set; } = 1d;

    /// <summary>How long the picture trails the player clock (speaker + decoder latency).</summary>
    public int VisualDelayMs
    {
        get => _visualDelayMs;
        set
        {
            _visualDelayMs = Math.Clamp(value, -300, 800);
            SaveSettings();
        }
    }

    public int ThemeIndex
    {
        get => _themeIndex;
        set
        {
            _themeIndex = ((value % Themes.Length) + Themes.Length) % Themes.Length;
            SaveSettings();
        }
    }

    public string ThemeName => Themes[_themeIndex].Name;

    public AveeNeonVisualizer()
    {
        ClipToBounds = true;
        LoadSettings();
        Loaded += (_, _) =>
        {
            _lastStamp = _clock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnFrame;
        };
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    /// <summary>Connects the stage to the analyzer and to the main player's clock.</summary>
    public void Attach(
        AudioSpectrumAnalyzer analyzer,
        Func<long> mediaTimeMs,
        Func<bool> isPlaying,
        Func<double>? playbackRate = null)
    {
        _analyzer = analyzer;
        _mediaTimeMs = mediaTimeMs;
        _isPlaying = isPlaying;
        _rate = playbackRate;
    }

    public void CycleTheme()
    {
        ThemeIndex = _themeIndex + 1;
        ShowToast(ThemeName);
    }

    /// <summary>Moves the visual delay by deltaMs and shows it on the stage. Returns the new value.</summary>
    public int NudgeDelay(int deltaMs)
    {
        VisualDelayMs = _visualDelayMs + deltaMs;
        ShowToast($"VISUAL SYNC  {_visualDelayMs} ms");
        return _visualDelayMs;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CycleTheme();
        e.Handled = true;
    }

    // ------------------------------------------------------------------ update
    private void OnFrame(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = now - _lastStamp;
        if (dt < 0.012d || !IsVisible)
            return;

        _lastStamp = now;
        Step(Math.Min(dt, 0.1d));
        InvalidateVisual();
    }

    private void Step(double dt)
    {
        _time += dt;
        _fade = Math.Min(1d, _fade + dt * 0.8d);

        bool playing = false;
        double bass = 0d, mid = 0d, high = 0d;
        OnsetWindow onsets = default;
        Array.Clear(_levelsRaw);
        _hasAudio = false;

        if (_analyzer is not null && _mediaTimeMs is not null)
        {
            playing = _isPlaying?.Invoke() ?? false;
            double playerMs = _mediaTimeMs();
            UpdateMediaClock(dt, playerMs, playing);

            double queryMs = _clockMs - _visualDelayMs;
            _hasAudio = _analyzer.Query(queryMs, _levelsRaw, out SpectrumInfo info);

            if (playing && _hasAudio)
            {
                bass = info.Bass;
                mid = info.Mid;
                high = info.High;

                if (_prevQueryMs >= 0d && queryMs > _prevQueryMs && queryMs - _prevQueryMs < 250d)
                    onsets = _analyzer.GetOnsets(_prevQueryMs, queryMs);
            }

            _prevQueryMs = queryMs;
        }

        if (!playing)
            Array.Clear(_levelsRaw);

        for (int i = 0; i < _levels.Length; i++)
            _levels[i] = Follow(_levels[i], _levelsRaw[i], dt, 45d, 9d);

        _bass = Follow(_bass, bass, dt, 30d, 7d);
        _mid = Follow(_mid, mid, dt, 22d, 6d);
        _high = Follow(_high, high, dt, 22d, 6d);

        if (onsets.Bass > 0f)
        {
            double s = onsets.Bass * 0.9d;
            _kick = Math.Max(_kick, s);
            if (s > 0.5d)
                _spike = Math.Max(_spike, s);
            SpawnShard(s, false);
            if (s > 0.6d)
                SpawnShard(s, false);
            if (s > 0.4d)
                _shocks.Add(new Shock { T = 0d, Strength = s });
        }

        if (onsets.Mid > 0f)
        {
            _snare = Math.Max(_snare, onsets.Mid);
            if (_shards.Count < MaxShards)
                SpawnShard(onsets.Mid * 0.7d, true);
        }

        if (onsets.High > 0f)
            _hat = Math.Max(_hat, onsets.High);

        _kick *= Math.Exp(-dt * 6.5d);
        _snare *= Math.Exp(-dt * 8d);
        _hat *= Math.Exp(-dt * 14d);
        _spike *= Math.Exp(-dt * 3.5d);

        for (int i = _shards.Count - 1; i >= 0; i--)
        {
            Shard s = _shards[i];
            s.Age += dt;
            s.X += s.Vx * dt;
            s.Y += s.Vy * dt;
            if (s.Age >= s.Life)
                _shards.RemoveAt(i);
        }

        for (int i = _shocks.Count - 1; i >= 0; i--)
        {
            _shocks[i].T += dt / 0.9d;
            if (_shocks[i].T >= 1d)
                _shocks.RemoveAt(i);
        }
    }

    /// <summary>
    /// libVLC reports the media time in coarse steps. Extrapolate with our own clock and
    /// nudge it toward the player whenever the player reports a new value (a tiny PLL).
    /// </summary>
    private void UpdateMediaClock(double dt, double playerMs, bool playing)
    {
        if (!playing)
        {
            _clockMs = playerMs;
            _lastPlayerMs = playerMs;
            return;
        }

        double rate = _rate?.Invoke() ?? 1d;
        if (rate <= 0d || double.IsNaN(rate))
            rate = 1d;

        _clockMs += dt * 1000d * rate;
        double error = playerMs - _clockMs;

        if (Math.Abs(error) > 250d)
            _clockMs = playerMs;
        else if (playerMs != _lastPlayerMs)
            _clockMs += error * 0.25d;

        _lastPlayerMs = playerMs;
    }

    private void SpawnShard(double strength, bool small)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 40d || h < 40d || _shards.Count >= MaxShards)
            return;

        double size = Math.Min(w, h);
        double sx, sy;
        switch (_rng.Next(4))
        {
            case 0: sx = -0.12d * w; sy = _rng.NextDouble() * h; break;
            case 1: sx = 1.12d * w; sy = _rng.NextDouble() * h; break;
            case 2: sx = _rng.NextDouble() * w; sy = -0.14d * h; break;
            default: sx = _rng.NextDouble() * w; sy = 1.14d * h; break;
        }

        double tx = w * (0.5d + (_rng.NextDouble() - 0.5d) * 0.5d);
        double ty = h * (0.5d + (_rng.NextDouble() - 0.5d) * 0.5d);
        double dx = tx - sx;
        double dy = ty - sy;
        double dist = Math.Max(1d, Math.Sqrt(dx * dx + dy * dy));
        double life = 0.9d + _rng.NextDouble() * 0.7d;
        double speed = dist / (life * 0.55d) * (small ? 0.8d : 1d);
        double length = size * ((small ? 0.20d : 0.34d) + strength * 0.22d + _rng.NextDouble() * 0.12d);
        double width = length * (0.22d + _rng.NextDouble() * 0.16d);

        _shards.Add(new Shard
        {
            X = sx,
            Y = sy,
            Vx = dx / dist * speed,
            Vy = dy / dist * speed,
            L = length,
            Wd = width,
            Angle = Math.Atan2(dy, dx) * 180d / Math.PI,
            Life = life,
            Spin = _rng.NextDouble() * Tau,
            Front = _rng.NextDouble() < 0.5d,
            Geometry = CreateShardGeometry(
                length, width,
                _rng.NextDouble() * 0.6d - 0.3d, _rng.NextDouble() * 0.6d - 0.3d,
                0.7d + _rng.NextDouble() * 0.6d, 0.7d + _rng.NextDouble() * 0.6d)
        });
    }

    private static Geometry CreateShardGeometry(double length, double width, double skewA, double skewB, double bulgeA, double bulgeB)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(-length / 2d, 0d), true, true);
            ctx.QuadraticBezierTo(new Point(length * skewA, -width * bulgeA), new Point(length / 2d, 0d), true, false);
            ctx.QuadraticBezierTo(new Point(length * skewB, width * bulgeB), new Point(-length / 2d, 0d), true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    // ------------------------------------------------------------------ render
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 20d || h < 20d)
            return;

        double size = Math.Min(w, h);
        Point center = new(w * 0.5d, h * 0.5d);
        double discRadius = size * 0.205d;
        Theme theme = Themes[_themeIndex];

        dc.PushClip(new RectangleGeometry(new Rect(0d, 0d, w, h)));
        dc.DrawRectangle(BaseBrush, null, new Rect(0d, 0d, w, h));

        DrawBackground(dc, theme, w, h, size, center);
        DrawRays(dc, theme, w, h, center);
        DrawBokeh(dc, theme, w, h, size);
        DrawDust(dc, theme, w, h, size);
        if (ShowBars)
            DrawBars(dc, theme, w, h);

        double zoom = 1d + _kick * 0.035d;
        double shake = Math.Sin(_time * 47d) * _kick * 0.5d;
        var camera = new TransformGroup();
        camera.Children.Add(new ScaleTransform(zoom, zoom, center.X, center.Y));
        camera.Children.Add(new RotateTransform(shake, center.X, center.Y));
        dc.PushTransform(camera);

        DrawShocks(dc, theme, center, discRadius, size);
        DrawShards(dc, theme, false);
        DrawRings(dc, theme, center, discRadius, size);
        DrawDisc(dc, theme, center, discRadius, size);
        DrawOrbit(dc, theme, center, discRadius, size);
        DrawShards(dc, theme, true);

        dc.Pop(); // camera

        DrawTimer(dc, theme, center, discRadius, size);
        DrawToast(dc, w, h);
        dc.DrawRectangle(VignetteBrush, null, new Rect(0d, 0d, w, h));

        if (_fade < 1d)
        {
            dc.PushOpacity(1d - _fade);
            dc.DrawRectangle(BlackBrush, null, new Rect(0d, 0d, w, h));
            dc.Pop();
        }

        dc.Pop(); // clip
    }

    private void DrawBackground(DrawingContext dc, Theme theme, double w, double h, double size, Point center)
    {
        double driftX = Math.Sin(_time * 0.13d);
        double driftY = Math.Cos(_time * 0.10d);

        DrawGlow(dc, new Point(w * (0.27d + driftX * 0.055d), h * (0.34d + driftY * 0.035d)),
            size * 0.80d, Alpha(theme.Deep, 9d + _mid * 22d));
        DrawGlow(dc, new Point(w * (0.78d - driftY * 0.045d), h * (0.69d + driftX * 0.04d)),
            size * 0.70d, Alpha(Color.FromRgb(60, 40, 190), 8d + _mid * 16d));
        DrawGlow(dc, center, size * 0.74d, Alpha(theme.Deep, 6d + _bass * 30d + _kick * 16d));
        DrawGlow(dc, center, size * 0.36d, Alpha(theme.Main, 3d + _kick * 34d));
    }

    private void DrawRays(DrawingContext dc, Theme theme, double w, double h, Point c)
    {
        const int count = 10;
        double length = Math.Max(w, h) * 0.9d;
        double alpha = 1.5d + _mid * 5d + _kick * 16d;

        var brush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = c,
            GradientOrigin = c,
            RadiusX = length,
            RadiusY = length
        };
        brush.GradientStops.Add(new GradientStop(Alpha(theme.Main, alpha), 0.12d));
        brush.GradientStops.Add(new GradientStop(Alpha(theme.Main, 0d), 1d));
        brush.Freeze();

        for (int i = 0; i < count; i++)
        {
            double angle = _time * 0.05d + i * Tau / count + Math.Sin(_time * 0.3d + i) * 0.05d;
            double width = 0.05d + 0.025d * Math.Sin(_time * 0.6d + i * 1.7d);

            var ray = new StreamGeometry();
            using (StreamGeometryContext ctx = ray.Open())
            {
                ctx.BeginFigure(c, true, true);
                ctx.LineTo(new Point(c.X + Math.Cos(angle - width) * length, c.Y + Math.Sin(angle - width) * length), true, false);
                ctx.LineTo(new Point(c.X + Math.Cos(angle + width) * length, c.Y + Math.Sin(angle + width) * length), true, false);
            }

            ray.Freeze();
            dc.DrawGeometry(brush, null, ray);
        }
    }

    private void DrawBokeh(DrawingContext dc, Theme theme, double w, double h, double size)
    {
        foreach (Bokeh b in BokehField)
        {
            double x = (b.X + _time * b.Speed * 0.006d + Math.Sin(_time * 0.2d + b.Seed) * 0.02d) % 1d;
            double y = (b.Y - _time * b.Speed * 0.010d) % 1d;
            if (x < 0d) x += 1d;
            if (y < 0d) y += 1d;

            double radius = size * b.Radius * (1d + _mid * 0.25d);
            double alpha = 10d + 10d * (0.5d + 0.5d * Math.Sin(_time * 0.7d + b.Seed)) + _mid * 30d + _kick * 10d;

            dc.PushOpacity(Math.Clamp(alpha / 255d, 0d, 1d));
            dc.DrawEllipse(theme.Bokeh[b.Color], null, new Point(x * w, y * h), radius, radius);
            dc.Pop();
        }
    }

    private void DrawDust(DrawingContext dc, Theme theme, double w, double h, double size)
    {
        EnsureDustPens(theme, size);

        foreach (Dust d in DustField)
        {
            double x = (d.X + _time * d.Speed * 0.004d * (1d + d.Depth)) % 1d;
            double y = (d.Y - _time * d.Speed * 0.006d * (1d + d.Depth)) % 1d;
            if (x < 0d) x += 1d;
            if (y < 0d) y += 1d;

            double twinkle = 0.5d + 0.5d * Math.Sin(_time * (0.8d + d.Speed) + d.Seed);
            double alpha = 30d + twinkle * 120d * (0.6d + d.Depth * 0.6d) + _hat * 60d;
            int level = Math.Clamp((int)(alpha / 16d), 0, 15);
            int depthClass = Math.Clamp((int)(d.Depth * 2.99d), 0, 2);
            double length = size * 0.0035d * d.Length * (1d + _kick * 2.2d + d.Depth);

            Pen pen = _dustPens[d.Color, level, depthClass]!;
            dc.DrawLine(pen,
                new Point(x * w, y * h),
                new Point(x * w - length * 0.9d, y * h + length * 0.42d));
        }
    }

    private void EnsureDustPens(Theme theme, double size)
    {
        // Pens depend on the theme colours and on the stage size; rebuild when either changes.
        if (_dustPens[0, 0, 0] is not null
            && Math.Abs(size - _dustPenSize) / Math.Max(size, 1d) < 0.03d
            && ReferenceEquals(_dustPenTheme, theme))
            return;

        _dustPenSize = size;
        _dustPenTheme = theme;
        _dustPens = new Pen?[3, 16, 3];

        for (int ci = 0; ci < 3; ci++)
        {
            for (int level = 0; level < 16; level++)
            {
                for (int depthClass = 0; depthClass < 3; depthClass++)
                {
                    double depth = (depthClass + 0.5d) / 3d;
                    Color c = theme.Dust[ci];
                    var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, level * 16 + 8), c.R, c.G, c.B));
                    brush.Freeze();
                    var pen = new Pen(brush, Math.Max(1d, size * 0.0016d * (1d + depth)))
                    {
                        StartLineCap = PenLineCap.Round,
                        EndLineCap = PenLineCap.Round
                    };
                    pen.Freeze();
                    _dustPens[ci, level, depthClass] = pen;
                }
            }
        }
    }

    private void DrawBars(DrawingContext dc, Theme theme, double w, double h)
    {
        const int count = 64;
        double barWidth = w / count;

        for (int i = 0; i < count; i++)
        {
            double distance = Math.Abs(i - (count - 1) / 2d) / (count / 2d);
            double level = LevelAt(distance * 0.86d * (AudioSpectrumAnalyzer.BandCount - 1));
            double height = Math.Pow(level, 1.4d) * h * 0.10d + 1.2d;
            double x = i * barWidth + barWidth * 0.22d;

            dc.DrawRoundedRectangle(theme.BarFill, null,
                new Rect(x, h - height, barWidth * 0.42d, height), 1.5d, 1.5d);
        }
    }

    private void DrawShocks(DrawingContext dc, Theme theme, Point c, double radius, double size)
    {
        foreach (Shock shock in _shocks)
        {
            double t = shock.T;
            double r = radius * (1.05d + 1.5d * (1d - Math.Pow(1d - t, 2.2d)));
            double alpha = Math.Pow(1d - t, 1.5d) * 150d * shock.Strength;
            var pen = new Pen(new SolidColorBrush(Alpha(theme.Main, alpha)), Math.Max(1.2d, size * 0.004d * (1d - t) + 0.8d));
            dc.DrawEllipse(null, pen, c, r, r);
        }
    }

    private void DrawShards(DrawingContext dc, Theme theme, bool front)
    {
        double intensity = Math.Clamp(BlobIntensity, 0d, 1.6d);
        if (intensity <= 0d)
            return;

        foreach (Shard s in _shards)
        {
            if (s.Front != front)
                continue;

            double t = Math.Clamp(s.Age / s.Life, 0d, 1d);
            double alpha = Math.Clamp(Math.Pow(Math.Sin(Math.PI * t), 0.7d) * 0.92d * intensity, 0d, 0.95d);
            if (alpha < 0.02d)
                continue;

            double wobble = 1d + 0.12d * Math.Sin(_time * 5d + s.Spin);
            double angle = s.Angle + Math.Sin(_time * 2d + s.Spin) * 8d;

            for (int k = 3; k >= 0; k--)
            {
                var group = new TransformGroup();
                group.Children.Add(new ScaleTransform(wobble, 1d / wobble));
                group.Children.Add(new RotateTransform(angle));
                group.Children.Add(new TranslateTransform(s.X - s.Vx * 0.035d * k, s.Y - s.Vy * 0.035d * k));
                dc.PushTransform(group);

                if (k == 0)
                {
                    DrawStroke(dc, s.Geometry, Alpha(theme.Main, 255d * 0.10d * alpha), s.Wd * 0.55d);
                    DrawStroke(dc, s.Geometry, Alpha(theme.Main, 255d * 0.18d * alpha), s.Wd * 0.26d);
                }

                double smear = k == 0 ? 1d : 0.22d / k;
                dc.PushOpacity(Math.Clamp(alpha * smear, 0d, 1d));
                dc.DrawGeometry(theme.ShardFill, null, s.Geometry);
                dc.Pop();

                dc.Pop(); // transform
            }
        }
    }

    private void DrawRings(DrawingContext dc, Theme theme, Point c, double radius, double size)
    {
        // Spiky bass star, only while a heavy kick is ringing out.
        if (_spike > 0.05d)
        {
            Geometry star = CreateRing(c, radius * 1.03d, size, 0d, 0d, true);
            dc.DrawGeometry(new SolidColorBrush(Alpha(theme.Main, 60d + _spike * 110d)), null, star);
            DrawStroke(dc, star, Alpha(theme.Main, 40d + _spike * 60d), size * 0.030d);
            DrawStroke(dc, star, Alpha(Color.FromRgb(214, 56, 255), 120d * Math.Min(1d, _spike * 2d)), size * 0.011d);
            DrawStroke(dc, star, Alpha(theme.Hot, 235d * Math.Min(1d, _spike * 2.5d)), Math.Max(1.2d, size * 0.0038d));
        }

        // Waveform double ring.
        double energy = 0.35d + _bass * 0.9d + _kick * 0.5d;
        (double offset, double amp, double a, double thin)[] rings =
        {
            (1.05d, size * 0.060d, 1.0d, 0.9d),
            (1.12d, size * 0.040d, 0.55d, 0.6d)
        };

        foreach (var ring in rings)
        {
            Geometry g = CreateRing(c, radius * ring.offset, size, ring.amp, ring.offset * 3d, false);
            DrawStroke(dc, g, Alpha(theme.Main, 20d * energy * ring.a), size * 0.020d);
            DrawStroke(dc, g, Alpha(theme.Main, 80d * energy * ring.a), size * 0.007d);
            DrawStroke(dc, g, Alpha(theme.Hot, (150d + 90d * Math.Min(1d, _bass * 1.5d)) * ring.a),
                Math.Max(1d, size * 0.0028d * ring.thin));
        }
    }

    private Geometry CreateRing(Point c, double radius, double size, double amp, double offset, bool spikes)
    {
        int bandMax = (int)((AudioSpectrumAnalyzer.BandCount - 1) * 0.85d);
        var geometry = new StreamGeometry();

        using (StreamGeometryContext ctx = geometry.Open())
        {
            for (int i = 0; i <= RingSamples; i++)
            {
                double t = (double)i / RingSamples;
                double angle = t * Tau - Math.PI / 2d;

                // Mirrored left/right: bass at the top and bottom, highs at the sides.
                double m = t < 0.5d ? t * 2d : (1d - t) * 2d;
                double sides = 1d - Math.Abs(2d * m - 1d);
                double level = LevelAt(sides * bandMax);

                double r;
                if (spikes)
                {
                    double tooth = 0.45d + 0.55d * Math.Pow(Math.Abs(Math.Sin(m * Math.PI * 14d)), 2d);
                    r = radius + Math.Pow(level, 1.5d) * tooth * size * 0.17d * _spike + _kick * size * 0.01d;
                }
                else
                {
                    double wave = Math.Sin(angle * 2d + _time * 0.8d + offset) * 0.30d;
                    r = radius + level * amp + wave * size * 0.004d * (1d + _bass * 2d);
                }

                Point p = new(c.X + Math.Cos(angle) * r, c.Y + Math.Sin(angle) * r);
                if (i == 0)
                    ctx.BeginFigure(p, spikes, true);
                else
                    ctx.LineTo(p, true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private void DrawDisc(DrawingContext dc, Theme theme, Point c, double radius, double size)
    {
        double r = radius * (1d + _kick * 0.05d + _bass * 0.015d);

        DrawGlow(dc, c, r * 1.35d, Alpha(theme.Deep, 30d + _bass * 70d));
        dc.DrawEllipse(DiscBrush,
            new Pen(new SolidColorBrush(Alpha(theme.Deep, 200d)), Math.Max(1.2d, size * 0.004d)),
            c, r, r);
        dc.DrawEllipse(null,
            new Pen(new SolidColorBrush(Alpha(theme.Main, 60d + _bass * 90d)), Math.Max(0.8d, size * 0.002d)),
            c, r * 0.94d, r * 0.94d);

        if (Logo is not null)
        {
            double logoSize = r * 1.45d;
            dc.PushClip(new EllipseGeometry(c, r * 0.88d, r * 0.88d));
            dc.PushOpacity(0.40d + _bass * 0.30d);
            dc.DrawImage(Logo, new Rect(c.X - logoSize * 0.5d, c.Y - logoSize * 0.5d, logoSize, logoSize));
            dc.Pop();
            dc.DrawEllipse(new SolidColorBrush(Alpha(theme.Deep, 38d)), null, c, r * 0.88d, r * 0.88d);
            dc.Pop();
        }
        else
        {
            FormattedText text = MakeText("YB", r * 0.8d, FontStyles.Normal, FontWeights.Bold, "Segoe UI",
                new SolidColorBrush(Alpha(theme.Hot, 150d)));
            dc.DrawText(text, new Point(c.X - text.Width / 2d, c.Y - text.Height / 2d));
        }
    }

    private void DrawOrbit(DrawingContext dc, Theme theme, Point c, double radius, double size)
    {
        const int count = 30;
        for (int i = 0; i < count; i++)
        {
            double angle = Tau * i / count + _time * (i % 2 == 0 ? 0.085d : -0.07d);
            double r = radius * (1.30d + 0.07d * Math.Sin(_time * 0.35d + i)) + Math.Sin(_time * 0.62d + i * 1.9d) * size * 0.004d;
            Point p = new(c.X + Math.Cos(angle) * r, c.Y + Math.Sin(angle) * r);
            double alpha = 22d + 64d * (0.5d + 0.5d * Math.Sin(_time * 0.9d + i * 0.8d)) + _hat * 80d;
            double dot = size * (0.0022d + (i % 4) * 0.00065d);

            if (i % 6 == 0)
                DrawGlow(dc, p, dot * 7d, Alpha(theme.Main, alpha * 0.45d));

            dc.DrawEllipse(new SolidColorBrush(Alpha(theme.Hot, alpha)), null, p, dot, dot);
        }
    }

    private void DrawTimer(DrawingContext dc, Theme theme, Point c, double radius, double size)
    {
        if (!_hasAudio)
            return;

        int seconds = Math.Max(0, (int)(_clockMs / 1000d));
        string text = $"{seconds / 60}:{seconds % 60:00}";
        if (_timerFormatted is null || text != _timerText)
        {
            _timerText = text;
            _timerFormatted = MakeText(text, size * 0.06d, FontStyles.Italic, FontWeights.Normal, "Georgia",
                new SolidColorBrush(Alpha(theme.Deep, 110d)));
        }

        dc.DrawText(_timerFormatted, new Point(c.X - _timerFormatted.Width / 2d, c.Y + radius * 1.62d - _timerFormatted.Height * 0.8d));
    }

    private void DrawToast(DrawingContext dc, double w, double h)
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (now > _toastUntil || _toastFormatted is null)
            return;

        double fade = Math.Clamp((_toastUntil - now) / 0.5d, 0d, 1d);
        dc.PushOpacity(fade);
        dc.DrawText(_toastFormatted, new Point(w * 0.5d - _toastFormatted.Width / 2d, h * 0.07d));
        dc.Pop();
    }

    private void ShowToast(string text)
    {
        Theme theme = Themes[_themeIndex];
        _toastFormatted = MakeText(text, 13d, FontStyles.Normal, FontWeights.SemiBold, "Segoe UI",
            new SolidColorBrush(Alpha(theme.Hot, 230d)));
        _toastUntil = _clock.Elapsed.TotalSeconds + 1.6d;
    }

    // ------------------------------------------------------------------ helpers
    private FormattedText MakeText(string text, double emSize, FontStyle style, FontWeight weight, string family, Brush brush)
    {
        return new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily(family), style, weight, FontStretches.Normal),
            Math.Max(8d, emSize),
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    private double LevelAt(double band)
    {
        int n = _levels.Length;
        band = Math.Clamp(band, 0d, n - 1);
        int i0 = (int)band;
        int i1 = Math.Min(n - 1, i0 + 1);
        double f = band - i0;
        return Math.Clamp(_levels[i0] * (1d - f) + _levels[i1] * f, 0d, 1d);
    }

    private static double Follow(double current, double target, double dt, double attack, double release)
    {
        double rate = target > current ? attack : release;
        return current + (target - current) * (1d - Math.Exp(-dt * rate));
    }

    private static Color Alpha(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Clamp(alpha, 0d, 255d), color.R, color.G, color.B);

    private static void DrawStroke(DrawingContext dc, Geometry geometry, Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), Math.Max(0.6d, thickness))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        dc.DrawGeometry(null, pen, geometry);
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
        brush.GradientStops.Add(new GradientStop(color, 0d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(color.A * 0.40d), color.R, color.G, color.B), 0.56d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1d));
        dc.DrawEllipse(brush, null, center, radius, radius);
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    // ------------------------------------------------------------ settings file
    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "YouBexPlayer", "visualizer.cfg");

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return;

            foreach (string line in File.ReadAllLines(SettingsPath))
            {
                string[] parts = line.Split('=', 2);
                if (parts.Length != 2 || !int.TryParse(parts[1].Trim(), out int value))
                    continue;

                if (parts[0].Trim() == "delay")
                    _visualDelayMs = Math.Clamp(value, -300, 800);
                else if (parts[0].Trim() == "theme")
                    _themeIndex = ((value % Themes.Length) + Themes.Length) % Themes.Length;
            }
        }
        catch
        {
            // Settings are optional.
        }
    }

    private void SaveSettings()
    {
        try
        {
            string path = SettingsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $"delay={_visualDelayMs}{Environment.NewLine}theme={_themeIndex}{Environment.NewLine}");
        }
        catch
        {
            // Settings are optional.
        }
    }

    // ------------------------------------------------------------- static setup
    private static RadialGradientBrush CreateVignette()
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5d, 0.5d),
            GradientOrigin = new Point(0.5d, 0.5d),
            RadiusX = 0.72d,
            RadiusY = 0.90d
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 3), 0d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 3), 0.35d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(30, 0, 0, 3), 0.62d));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(235, 0, 0, 3), 1d));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateDiscBrush()
    {
        var brush = new RadialGradientBrush(Color.FromRgb(8, 4, 18), Color.FromRgb(1, 0, 4));
        brush.Freeze();
        return brush;
    }

    private static Dust[] CreateDust()
    {
        var random = new Random(4151);
        var result = new Dust[260];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = new Dust(
                random.NextDouble(),
                random.NextDouble(),
                random.NextDouble() * Tau,
                0.2d + random.NextDouble() * 1.3d,
                0.9d + random.NextDouble() * 1.6d,
                random.Next(3),
                random.NextDouble());
        }

        return result;
    }

    private static Bokeh[] CreateBokeh()
    {
        var random = new Random(991);
        var result = new Bokeh[16];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = new Bokeh(
                random.NextDouble(),
                random.NextDouble(),
                random.NextDouble() * Tau,
                0.03d + random.NextDouble() * 0.06d,
                0.2d + random.NextDouble() * 0.5d,
                random.Next(3));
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
                uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);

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

    private readonly record struct Dust(
        double X, double Y, double Seed, double Speed, double Length, int Color, double Depth);

    private readonly record struct Bokeh(
        double X, double Y, double Seed, double Radius, double Speed, int Color);
}
