using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace YouBexPlayer;

/// <summary>
/// Original YouBex circular spectrum artwork. It draws frequency bars from
/// live PCM data rather than reusing Avee Player artwork or source code.
/// </summary>
public sealed class CircularVisualizer : FrameworkElement
{
    private const int BarCount = 96;
    private float[] _levels = new float[72];
    private bool _isPlaying;
    private double _phase;

    public void UpdateSpectrum(float[] levels, bool isPlaying)
    {
        _levels = levels ?? new float[72];
        _isPlaying = isPlaying;
        _phase += isPlaying ? 0.025d : 0.008d;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 10 || height < 10)
            return;

        double size = Math.Min(width, height);
        double scale = size / 430d;
        Point center = new(width / 2d, height / 2d);

        double outerRadius = 187d * scale;
        double innerBarRadius = 119d * scale;

        var halo = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        halo.GradientStops.Add(new GradientStop(Color.FromArgb(38, 255, 55, 103), 0.36));
        halo.GradientStops.Add(new GradientStop(Color.FromArgb(20, 205, 65, 235), 0.70));
        halo.GradientStops.Add(new GradientStop(Color.FromArgb(0, 8, 4, 16), 1.0));
        dc.DrawEllipse(halo, null, center, outerRadius + (22 * scale), outerRadius + (22 * scale));

        var dimRing = new Pen(new SolidColorBrush(Color.FromArgb(58, 234, 95, 192)), 1.0 * scale);
        dc.DrawEllipse(null, dimRing, center, outerRadius, outerRadius);
        dc.DrawEllipse(null, dimRing, center, innerBarRadius - (12 * scale), innerBarRadius - (12 * scale));

        for (int i = 0; i < BarCount; i++)
        {
            double angle = ((Math.PI * 2d * i) / BarCount) - (Math.PI / 2d);
            int bandIndex = (int)((long)i * _levels.Length / BarCount);
            float level = _levels.Length > 0 ? _levels[bandIndex] : 0f;

            // Keep a soft idle glow when no song is playing.
            double idle = _isPlaying ? 0d : 1.5d;
            double beat = _isPlaying ? level * 52d : level * 8d;
            double length = (5d + idle + beat) * scale;

            double startRadius = innerBarRadius;
            double endRadius = startRadius + length;

            Point start = new(
                center.X + Math.Cos(angle) * startRadius,
                center.Y + Math.Sin(angle) * startRadius);
            Point end = new(
                center.X + Math.Cos(angle) * endRadius,
                center.Y + Math.Sin(angle) * endRadius);

            double hue = (double)i / (BarCount - 1);
            Color color = hue < 0.5d
                ? Blend(Color.FromRgb(255, 62, 103), Color.FromRgb(246, 73, 190), hue * 2d)
                : Blend(Color.FromRgb(246, 73, 190), Color.FromRgb(145, 88, 255), (hue - 0.5d) * 2d);

            byte alpha = (byte)(170 + (level * 85));
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)), 2.8d * scale)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };

            dc.DrawLine(pen, start, end);
        }

        // The centre is a custom YouBex vinyl-style disc.
        var discBrush = new LinearGradientBrush(
            Color.FromRgb(74, 18, 52),
            Color.FromRgb(13, 7, 22),
            45d);
        var discBorder = new Pen(new SolidColorBrush(Color.FromArgb(190, 255, 87, 184)), 1.4d * scale);
        dc.DrawEllipse(discBrush, discBorder, center, 104d * scale, 104d * scale);

        var innerDisc = new RadialGradientBrush(
            Color.FromRgb(82, 25, 77),
            Color.FromRgb(17, 8, 28));
        dc.DrawEllipse(innerDisc, new Pen(new SolidColorBrush(Color.FromArgb(90, 238, 105, 201)), 1d * scale),
            center, 82d * scale, 82d * scale);

        // Thin rotating groove details make the centre resemble a record.
        for (int groove = 0; groove < 3; groove++)
        {
            double radius = (57d + groove * 9d) * scale;
            dc.DrawEllipse(null,
                new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 110, 196)), 0.8d * scale),
                center, radius, radius);
        }

        DrawCenteredText(dc, "YB", center, 39d * scale, FontWeights.Bold,
            new SolidColorBrush(Color.FromRgb(238, 248, 255)));
        DrawCenteredText(dc, "YOUBEX", new Point(center.X, center.Y + (43d * scale)),
            9.5d * scale, FontWeights.SemiBold,
            new SolidColorBrush(Color.FromRgb(255, 115, 198)));
    }

    private void DrawCenteredText(DrawingContext dc, string value, Point center,
        double fontSize, FontWeight weight, Brush brush)
    {
        var text = new FormattedText(
            value,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            fontSize,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        dc.DrawText(text, new Point(center.X - (text.Width / 2d), center.Y - (text.Height / 2d)));
    }

    private static Color Blend(Color first, Color second, double amount)
    {
        amount = Math.Clamp(amount, 0d, 1d);
        return Color.FromRgb(
            (byte)(first.R + ((second.R - first.R) * amount)),
            (byte)(first.G + ((second.G - first.G) * amount)),
            (byte)(first.B + ((second.B - first.B) * amount)));
    }
}
