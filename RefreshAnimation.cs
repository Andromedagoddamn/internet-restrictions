using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

public sealed class RefreshAnimation : FrameworkElement
{
    // Each pose describes a ribbon from tail to tip, including its bend and width.
    private sealed class Pose
    {
        public readonly double Time, Width, Opacity;
        public readonly Point Tail, Bend, Tip;

        public Pose(double time, double tx, double ty, double bx, double by,
                    double ex, double ey, double width, double opacity)
        {
            Time = time;
            Tail = new Point(tx, ty);
            Bend = new Point(bx, by);
            Tip = new Point(ex, ey);
            Width = width;
            Opacity = opacity;
        }
    }

    private const double Period = 10;
    private static readonly Pose[] MainFlow = {
        new Pose(0, 12, 0, 13, 6, 14, 12, 3.8, .83),
        new Pose(.5, 14, -2, 15, 0, 16, 2, 2.8, .14),
        new Pose(.56, 23, 36, 24, 35, 25, 34, 3, 0),
        new Pose(.9, 17, 29, 24, 30, 26, 22, 4.1, 1),
        new Pose(1.45, 26, 25, 30, 14, 20, 12, 4.7, 1),
        new Pose(1.9, 24, 12, 9, 6, 12, 23, 5.2, 1),
        new Pose(2.35, 11, 19, 9, 32, 24, 26, 4.3, 1),
        new Pose(2.68, 11, 21, 12, 31, 19, 27, 3.7, .94),
        new Pose(3.12, 13, 12, 25, 11, 29, 20, 4.6, 1),
        new Pose(3.55, 22, 10, 30, 8, 26, 18, 3.8, .94),
        new Pose(4.05, 29, 14, 32, 22, 25, 26, 4.4, .94),
        new Pose(4.55, 24, 25, 28, 29, 30, 34, 3.1, .52),
        new Pose(4.95, 29, 36, 30, 38, 31, 40, 2.6, 0),
        new Pose(5.12, 18, 40, 18, 38, 19, 36, 3.0, 0),
        new Pose(5.58, 13, 27, 21, 32, 26, 23, 4.3, 1),
        new Pose(6.08, 12, 22, 9, 9, 25, 12, 4.8, 1),
        new Pose(6.5, 10, 21, 12, 8, 25, 12, 4.9, 1),
        new Pose(7.05, 13, 22, 14, 31, 25, 25, 4.9, 1),
        new Pose(7.5, 25, 17, 24, 7, 11, 14, 4.2, .98),
        new Pose(8.02, 14, 12, 10, 6, 8, 3, 3.7, .68),
        new Pose(8.43, 7, -1, 6, -2, 5, -3, 2.8, 0),
        new Pose(8.52, 16, 40, 15, 37, 14, 35, 3, 0),
        new Pose(9.02, 12, 23, 12, 31, 25, 27, 4.1, 1),
        new Pose(9.48, 18, 27, 26, 33, 28, 23, 4.3, .92),
        new Pose(9.7, 28, 29, 31, 34, 32, 38, 2.8, 0),
        new Pose(9.74, 10, -5, 11, -1, 12, 3, 3.2, 0),
        new Pose(10, 12, 0, 13, 6, 14, 12, 3.8, .83)
    };

    private static readonly Pose[] Companion = {
        new Pose(0, 23, 26, 26, 30, 29, 32, 3.5, .61),
        new Pose(.62, 24, 35, 25, 38, 26, 40, 2.7, 0),
        new Pose(2.05, 21, 27, 24, 27, 26, 24, 2.8, 0),
        new Pose(2.66, 23, 23, 26, 29, 30, 26, 3.6, .95),
        new Pose(3.14, 27, 16, 31, 20, 34, 21, 3.7, .72),
        new Pose(3.48, 34, 11, 37, 10, 39, 9, 2.5, 0),
        new Pose(6.08, 23, 10, 26, 9, 29, 7, 3, 0),
        new Pose(6.54, 23, 13, 29, 10, 31, 5, 4.1, .72),
        new Pose(7.02, 16, 15, 17, 22, 24, 23, 3.8, .90),
        new Pose(7.54, 11, 13, 7, 19, 1, 16, 3.0, .66),
        new Pose(7.91, -1, 15, -3, 15, -5, 14, 2.5, 0),
        new Pose(9.05, 28, 25, 30, 22, 32, 21, 2.8, 0),
        new Pose(9.56, 26, 23, 30, 21, 31, 18, 3.6, .78),
        new Pose(10, 23, 26, 26, 30, 29, 32, 3.5, .61)
    };

    private static readonly DependencyProperty PhaseProperty = DependencyProperty.Register(
        "Phase", typeof(double), typeof(RefreshAnimation),
        new FrameworkPropertyMetadata(1.9, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush RibbonBrush = CreateBrush();

    private static Brush CreateBrush()
    {
        var brush = new RadialGradientBrush { RadiusX = .65, RadiusY = .65 };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(91, 254, 77), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(23, 240, 145), .46));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(15, 224, 199), .74));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(97, 209, 240), 1));
        brush.Freeze();
        return brush;
    }

    public static void Attach(Window window)
    {
        var host = (Grid)window.FindName("RefreshFlow");
        var icon = new RefreshAnimation { Effect = new BlurEffect { Radius = 1.15 } };
        host.Children.Add(icon);
        var motion = new DoubleAnimation(0, Period, TimeSpan.FromSeconds(Period)) {
            RepeatBehavior = RepeatBehavior.Forever
        };
        motion.Freeze();
        Action update = delegate {
            bool animate = icon.IsVisible && window.WindowState != WindowState.Minimized &&
                           SystemParameters.ClientAreaAnimation;
            icon.BeginAnimation(PhaseProperty, animate ? motion : null);
        };
        System.ComponentModel.PropertyChangedEventHandler settingsChanged = (sender, e) => {
            if (e.PropertyName == "ClientAreaAnimation") update();
        };
        icon.IsVisibleChanged += (sender, e) => update();
        window.StateChanged += (sender, e) => update();
        window.Loaded += (sender, e) => SystemParameters.StaticPropertyChanged += settingsChanged;
        window.Closed += (sender, e) => SystemParameters.StaticPropertyChanged -= settingsChanged;
        update();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double time = (double)GetValue(PhaseProperty);
        DrawFlow(dc, Companion, time);
        DrawFlow(dc, MainFlow, time);
    }

    private static void DrawFlow(DrawingContext dc, Pose[] poses, double time)
    {
        int i = 0;
        while (i < poses.Length - 2 && time > poses[i + 1].Time) i++;
        Pose a = poses[i], b = poses[i + 1];
        if (a.Opacity == 0 && b.Opacity == 0) return;
        double t = (time - a.Time) / (b.Time - a.Time);
        double opacity = a.Opacity + (b.Opacity - a.Opacity) * t;
        // A periodic cubic spline keeps velocity continuous through each pose.
        Pose previous = i == 0 ? poses[poses.Length - 2] : poses[i - 1];
        Pose next = i + 2 == poses.Length ? poses[1] : poses[i + 2];
        double dt = b.Time - a.Time;
        double incoming = dt / (b.Time - previous.Time + (i == 0 ? Period : 0));
        double outgoing = dt / (next.Time - a.Time + (i + 2 == poses.Length ? Period : 0));
        Point tail = Spline(previous.Tail, a.Tail, b.Tail, next.Tail, t, incoming, outgoing);
        Point bend = Spline(previous.Bend, a.Bend, b.Bend, next.Bend, t, incoming, outgoing);
        Point tip = Spline(previous.Tip, a.Tip, b.Tip, next.Tip, t, incoming, outgoing);
        double width = a.Width + (b.Width - a.Width) * t;

        // Sweep a soft, tapered outline around the moving quadratic spine.
        var shape = new StreamGeometry();
        using (var ctx = shape.Open())
        {
            const int count = 40;
            for (int j = 0; j < count; j++)
            {
                double angle = 2 * Math.PI * j / count;
                double u = (1 - Math.Cos(angle)) * .5;
                Point left = tail + (bend - tail) * u;
                Point right = bend + (tip - bend) * u;
                Point center = left + (right - left) * u;
                Vector tangent = right - left;
                if (tangent.LengthSquared < .000001) tangent = tip - tail;
                double radius = width * Math.Sin(angle) * (1.2 - .3 * u);
                Vector normal = new Vector(-tangent.Y, tangent.X) / Math.Max(.001, tangent.Length);
                Point edge = center + normal * radius;
                if (j == 0) ctx.BeginFigure(edge, true, true);
                else ctx.LineTo(edge, true, true);
            }
        }
        shape.Freeze();
        dc.PushOpacity(opacity);
        dc.DrawGeometry(RibbonBrush, null, shape);
        dc.Pop();
    }

    private static Point Spline(Point prev, Point a, Point b, Point next, double t,
                                double incoming, double outgoing)
    {
        double s = 1 - t;
        return a + (b - a) * (t * t * (3 - 2 * t))
                 + (b - prev) * (incoming * t * s * s)
                 - (next - a) * (outgoing * t * t * s);
    }
}
