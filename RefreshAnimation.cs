using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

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

    // Spatial frequency, travel direction, lobes, and palette give each surface its own motion.
    private struct Wave
    {
        public readonly double Cycles, Speed, Lift, Braid, Hue, Offset;

        public Wave(double cycles, double speed, double lift, double braid, double hue, double offset)
        {
            Cycles = cycles; Speed = speed; Lift = lift; Braid = braid; Hue = hue; Offset = offset;
        }

        public Wave Toward(Wave other, double amount)
        {
            return new Wave(Mix(Cycles, other.Cycles, amount), Mix(Speed, other.Speed, amount),
                Mix(Lift, other.Lift, amount), Mix(Braid, other.Braid, amount),
                Mix(Hue, other.Hue, amount), Mix(Offset, other.Offset, amount));
        }
    }

    private static readonly Wave[] Profiles = {
        new Wave(.9, 1.8, 3.2, .40,  .00, 0),   // Refresh: the original ribbon poses.
        new Wave(1.7, 2.4, 3.4, .58,  .02, .7),  // Search: a fast double ripple.
        new Wave(.92, -1.7, 5.3, .18, .18, 1.2), // Allow: a broad green swell.
        new Wave(1.3,  1.8, 4.7, .85,-.16, 2.1), // Block: two converging red crests.
        new Wave(.8,   1.2, 4.2, .20, .09, .3),  // Application: a long tide.
        new Wave(2.1, -2.7, 2.8, .70, .03, 1.5), // PID: close, quick echoes.
        new Wave(1.35, 1.3, 3.3, .35, .06, 2.8), // Path: rolling bands.
        new Wave(1.8,  2.0, 3.7, .90,-.05, 2)   // Internet: a braided pulse.
    };

    private readonly DrawingVisual visual = new DrawingVisual();
    private Grid root;
    private Window window;
    private FrameworkElement refresh, search, allow, block, glyph;
    private Rect bounds;
    private Point magnet = new Point(.5, .5);
    private Wave wave = Profiles[0];
    private double spread, phase = 1.9, travel, waveMotion;
    private TimeSpan? previousFrame;
    private bool rendering;

    private RefreshAnimation()
    {
        IsHitTestVisible = false;
        AddVisualChild(visual);
    }

    protected override int VisualChildrenCount { get { return 1; } }
    protected override Visual GetVisualChild(int index) { return visual; }

    public static void Attach(Window window)
    {
        var root = (Grid)window.FindName("AnimationRoot");
        var flow = new RefreshAnimation {
            window = window,
            root = root,
            refresh = (FrameworkElement)window.FindName("RefreshButton"),
            search = (FrameworkElement)window.FindName("SearchSurfaceTarget"),
            allow = (FrameworkElement)window.FindName("AllowButton"),
            block = (FrameworkElement)window.FindName("BlockButton"),
            glyph = (FrameworkElement)window.FindName("RefreshGlyph")
        };

        // The overlay and every hover target share the root's layout coordinates.
        Grid.SetRowSpan(flow, root.RowDefinitions.Count);
        root.Children.Add(flow);
        root.SizeChanged += (sender, e) => flow.DrawFrame(0);
        window.Loaded += (sender, e) => flow.UpdateRendering();
        window.IsVisibleChanged += (sender, e) => flow.UpdateRendering();
        window.StateChanged += (sender, e) => flow.UpdateRendering();
        window.Closed += (sender, e) => {
            flow.SetRendering(false);
            SystemParameters.StaticPropertyChanged -= flow.SettingsChanged;
        };
        SystemParameters.StaticPropertyChanged += flow.SettingsChanged;
    }

    private void SettingsChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "ClientAreaAnimation") UpdateRendering();
    }

    private void UpdateRendering()
    {
        SetRendering(window.IsLoaded && window.IsVisible && window.WindowState != WindowState.Minimized &&
                     SystemParameters.ClientAreaAnimation);
        if (!rendering && window.IsVisible && window.WindowState != WindowState.Minimized)
            DrawFrame(0);
    }

    private void SetRendering(bool active)
    {
        if (rendering == active) return;
        rendering = active;
        previousFrame = null;
        if (active) CompositionTarget.Rendering += RenderFrame;
        else CompositionTarget.Rendering -= RenderFrame;
    }

    private void RenderFrame(object sender, EventArgs e)
    {
        TimeSpan time = ((RenderingEventArgs)e).RenderingTime;
        if (time == previousFrame) return;
        double dt = previousFrame.HasValue ? Clamp((time - previousFrame.Value).TotalSeconds, 0, .05) : 0;
        previousFrame = time;
        DrawFrame(dt);
    }

    private FrameworkElement FindTarget(Point pointer, out int profile)
    {
        profile = 0;
        if (!root.IsMouseOver) return refresh;

        // Bounds also make the disabled action buttons responsive and include the search icon.
        if (BoundsOf(search).Contains(pointer)) { profile = 1; return search; }
        if (BoundsOf(allow).Contains(pointer)) { profile = 2; return allow; }
        if (BoundsOf(block).Contains(pointer)) { profile = 3; return block; }

        DependencyObject hit = root.InputHitTest(pointer) as DependencyObject;
        while (hit != null && hit != root)
        {
            var cell = hit as DataGridCell;
            var header = hit as DataGridColumnHeader;
            DataGridColumn column = cell != null ? cell.Column : (header == null ? null : header.Column);
            if (column != null)
            {
                profile = 4 + Math.Min(column.DisplayIndex, 3);
                return (FrameworkElement)hit;
            }

            var content = hit as FrameworkContentElement;
            hit = content != null ? content.Parent : VisualTreeHelper.GetParent(hit);
        }

        return refresh;
    }

    private Rect BoundsOf(FrameworkElement element)
    {
        return new Rect(element.TranslatePoint(new Point(), root), element.RenderSize);
    }

    private void DrawFrame(double dt)
    {
        if (refresh.ActualWidth <= 0 || !refresh.IsVisible) return;
        bool motion = SystemParameters.ClientAreaAnimation;
        Point pointer = motion ? Mouse.GetPosition(root) : new Point();
        int profile = 0;
        FrameworkElement target = motion ? FindTarget(pointer, out profile) : refresh;
        Rect destination = BoundsOf(target);
        if (target is DataGridCell)
        {
            // Virtualized rows may extend past the scrolling viewport.
            for (DependencyObject node = target; node != null && node != root; node = VisualTreeHelper.GetParent(node))
            {
                var viewport = node as ScrollContentPresenter;
                if (viewport == null) continue;
                destination.Intersect(BoundsOf(viewport));
                break;
            }
        }

        if (destination.IsEmpty || destination.Width < 2 || destination.Height < 3)
        {
            target = refresh;
            profile = 0;
            destination = BoundsOf(refresh);
        }

        Point pull = target == refresh && !destination.Contains(pointer) ? new Point(.5, .5) :
            new Point(Clamp((pointer.X - destination.X) / destination.Width, 0, 1),
                      Clamp((pointer.Y - destination.Y) / destination.Height, 0, 1));
        double stretch = target == refresh ? 0 : Smooth(Clamp((destination.Width / destination.Height - 1.15) / .45, 0, 1));
        bool snap = bounds.Width == 0 || !motion;
        double move = snap ? 1 : 1 - Math.Exp(-dt * 13);
        double morph = snap ? 1 : 1 - Math.Exp(-dt * 9);
        bounds = new Rect(Mix(bounds.X, destination.X, move), Mix(bounds.Y, destination.Y, move),
                          Mix(bounds.Width, destination.Width, move), Mix(bounds.Height, destination.Height, move));
        magnet += (pull - magnet) * (snap ? 1 : 1 - Math.Exp(-dt * 11));
        wave = wave.Toward(Profiles[profile], morph);
        spread = Mix(spread, stretch, morph);
        travel = Mix(travel, target == refresh ? 0 : 1, move);
        waveMotion += dt * wave.Speed;
        phase = (phase + dt) % Period;
        glyph.Opacity = .62 * travel;

        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(bounds, 9, 9));
            DrawFlow(dc, MainFlow, motion ? phase : 1.9, 0);
            DrawFlow(dc, Companion, motion ? phase : 1.9, 1);
            dc.Pop();
        }
    }

    private void DrawFlow(DrawingContext dc, Pose[] poses, double time, int ribbon)
    {
        int i = 0;
        while (i < poses.Length - 2 && time > poses[i + 1].Time) i++;
        Pose a = poses[i], b = poses[i + 1];
        double t = (time - a.Time) / (b.Time - a.Time);
        double opacity = Mix(Mix(a.Opacity, b.Opacity, t), ribbon == 0 ? .81 : .54, spread);
        if (opacity < .005) return;

        Pose previous = i == 0 ? poses[poses.Length - 2] : poses[i - 1];
        Pose next = i + 2 == poses.Length ? poses[1] : poses[i + 2];
        double dt = b.Time - a.Time;
        double incoming = dt / (b.Time - previous.Time + (i == 0 ? Period : 0));
        double outgoing = dt / (next.Time - a.Time + (i + 2 == poses.Length ? Period : 0));
        Point tail = Spline(previous.Tail, a.Tail, b.Tail, next.Tail, t, incoming, outgoing);
        Point bend = Spline(previous.Bend, a.Bend, b.Bend, next.Bend, t, incoming, outgoing);
        Point tip = Spline(previous.Tip, a.Tip, b.Tip, next.Tip, t, incoming, outgoing);
        double width = Mix(a.Width, b.Width, t);
        double scale = Math.Min(1, Math.Min(bounds.Width, bounds.Height) / 40);
        double peak = Clamp(magnet.X, .04, .96);

        var shape = new StreamGeometry();
        using (var ctx = shape.Open())
        {
            const int count = 104;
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
                Point compact = new Point(bounds.Width * .5 + (edge.X - 19) * scale + (magnet.X - .5) * 7 * scale,
                                          bounds.Height * .5 + (edge.Y - 19) * scale + (magnet.Y - .5) * 7 * scale);

                double delta = u - peak;
                double attraction = Math.Exp(-delta * delta * 42);
                double rhythm = 2 * Math.PI * (wave.Cycles * u) + waveMotion + wave.Offset;
                double y = Math.Sin(rhythm + ribbon * 1.38) * wave.Lift
                         + Math.Sin((u * 16) - waveMotion * .68) * wave.Braid * (ribbon == 0 ? 1.5 : -2.8)
                         - attraction * (2.5 + (1 - magnet.Y) * 3);
                double baseline = bounds.Height * (.866 + .071 * Math.Tanh(y / 5));
                double thickness = Math.Min((ribbon == 0 ? 1.65 : 1.05) + attraction * 1.25, bounds.Height * .046);
                // Compress the crests into the lower edge so the labels stay legible.
                Point wide = new Point(u * bounds.Width, baseline + thickness * Math.Sin(angle));
                Point point = new Point(bounds.X + Mix(compact.X, wide.X, spread), bounds.Y + Mix(compact.Y, wide.Y, spread));
                if (j == 0) ctx.BeginFigure(point, true, true);
                else ctx.LineTo(point, true, true);
            }
        }

        double centerStop = Clamp(Mix(.52, peak, spread) + .09 * Math.Sin(time * Math.PI / 5 + ribbon), .12, .88);
        var brush = new LinearGradientBrush { StartPoint = new Point(0, .6), EndPoint = new Point(1, .4) };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 61, 64), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 125, 51), centerStop * .58));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 213, 91), centerStop));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(176, 235, 83), Mix(centerStop, 1, .52 - wave.Hue)));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(48, 239, 115), 1));
        dc.PushOpacity(opacity);
        dc.DrawGeometry(brush, null, shape);
        dc.Pop();
    }

    private static double Clamp(double value, double min, double max)
    {
        return Math.Max(min, Math.Min(max, value));
    }

    private static double Mix(double from, double to, double amount)
    {
        return from + (to - from) * amount;
    }

    private static double Smooth(double amount)
    {
        return amount * amount * (3 - 2 * amount);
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
