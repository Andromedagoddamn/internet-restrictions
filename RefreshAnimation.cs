using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

public sealed class RefreshAnimation : FrameworkElement
{
    // Spatial frequency, travel direction, lobes, and palette give each surface its own motion.
    private struct Wave
    {
        public readonly double Cycles, Speed, Lift, Harmonic, Hue, Offset;

        public Wave(double cycles, double speed, double lift, double harmonic, double hue, double offset)
        {
            Cycles = cycles; Speed = speed; Lift = lift; Harmonic = harmonic; Hue = hue; Offset = offset;
        }

        public Wave Toward(Wave other, double amount)
        {
            return new Wave(Mix(Cycles, other.Cycles, amount), Mix(Speed, other.Speed, amount),
                Mix(Lift, other.Lift, amount), Mix(Harmonic, other.Harmonic, amount),
                Mix(Hue, other.Hue, amount), Mix(Offset, other.Offset, amount));
        }
    }

    private static readonly Wave[] Profiles = {
        new Wave(.90,  1.65,  .96, .12,  .00, 0),   // Refresh: a compact, rolling crest.
        new Wave(1.20, 1.65,  .82, .26,  .04, .7),  // Search: a soft swell and its echo.
        new Wave(.67, -1.15, 1.05, .09,  .16, 1.2), // Allow: a broad green tide.
        new Wave(1.05, 1.90, 1.12, .38, -.15, 2.1), // Block: a steeper red swell.
        new Wave(.73,  1.08,  .85, .12,  .09, .3),  // Application: a slow roll.
        new Wave(1.48,-1.92,  .69, .16,  .03, 1.5), // PID: a quick double crest.
        new Wave(1.35, 1.30,  .81, .21,  .06, 2.8), // Path: two overlapping swells.
        new Wave(.94,  1.73,  .92, .32, -.05, 2)    // Internet: a rising pulse.
    };

    private readonly DrawingVisual visual = new DrawingVisual();
    private Grid root;
    private Window window;
    private FrameworkElement refresh, search, allow, block, glyph;
    private Rect bounds;
    private Point magnet = new Point(.5, .5);
    private Wave wave = Profiles[0];
    private double spread, travel, waveMotion;
    private double resizeDisplacement, resizeVelocity;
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
        var layoutScale = new ScaleTransform(1, 1);
        root.LayoutTransform = layoutScale;
        Action resize = delegate {
            double scale = Clamp(Math.Min(window.ActualWidth / 1080.0, window.ActualHeight / 700.0), .85, 1.15);
            layoutScale.ScaleX = scale;
            layoutScale.ScaleY = scale;
        };
        window.SizeChanged += (sender, e) => resize();
        window.Loaded += (sender, e) => resize();
        var flow = new RefreshAnimation {
            window = window,
            root = root,
            refresh = (FrameworkElement)window.FindName("RefreshButton"),
            search = (FrameworkElement)window.FindName("SearchSurfaceTarget"),
            allow = (FrameworkElement)window.FindName("AllowButton"),
            block = (FrameworkElement)window.FindName("BlockButton"),
            glyph = (FrameworkElement)window.FindName("RefreshGlyph")
        };
        window.SizeChanged += (sender, e) => flow.OnWindowResize(e);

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
        else
        {
            CompositionTarget.Rendering -= RenderFrame;
            resizeDisplacement = 0;
            resizeVelocity = 0;
        }
    }

    private void OnWindowResize(SizeChangedEventArgs e)
    {
        if (!rendering || !SystemParameters.ClientAreaAnimation || e.PreviousSize.Width <= 0 || e.PreviousSize.Height <= 0)
            return;

        double widthChange = (e.NewSize.Width - e.PreviousSize.Width) / e.PreviousSize.Width;
        double heightChange = (e.NewSize.Height - e.PreviousSize.Height) / e.PreviousSize.Height;
        resizeVelocity = Clamp(resizeVelocity + (widthChange + heightChange * .5) * 2.4, -1.5, 1.5);
    }

    private void UpdateResizeMotion(double elapsed)
    {
        // Small fixed steps keep the damped spring stable at different frame rates.
        while (elapsed > 0)
        {
            double step = Math.Min(elapsed, 1.0 / 120);
            resizeVelocity += (-42 * resizeDisplacement - 10 * resizeVelocity) * step;
            resizeDisplacement = Clamp(resizeDisplacement + resizeVelocity * step, -.12, .12);
            elapsed -= step;
        }
    }

    private void RenderFrame(object sender, EventArgs e)
    {
        TimeSpan time = ((RenderingEventArgs)e).RenderingTime;
        if (time == previousFrame) return;
        double dt = previousFrame.HasValue ? Clamp((time - previousFrame.Value).TotalSeconds, 0, .05) : 0;
        previousFrame = time;
        UpdateResizeMotion(dt);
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
        waveMotion = (waveMotion + dt * wave.Speed) % (2 * Math.PI);
        glyph.Opacity = .62 * travel;

        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(bounds, 9, 9));
            DrawWater(dc, motion ? waveMotion : .7);
            dc.Pop();
        }
    }

    private void DrawWater(DrawingContext dc, double phase)
    {
        double compactWidth = Math.Min(29, bounds.Width * .78);
        double x = Mix(bounds.X + (bounds.Width - compactWidth) * .5 + (magnet.X - .5) * 5, bounds.X, spread);
        double width = Mix(compactWidth, bounds.Width, spread);
        double height = Mix(Math.Min(21, bounds.Height * .70), bounds.Height * .35, spread) * (1 + resizeDisplacement);
        double bottom = Mix(bounds.Y + bounds.Height * .68 + (magnet.Y - .5) * 4, bounds.Bottom, spread);
        double peak = Mix(.5, Clamp(magnet.X, .04, .96), Mix(.35, 1, spread));

        // Two filled surfaces share a base. The far one carries the soft reflection of the near crest.
        var fade = new LinearGradientBrush {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(x, bottom - height),
            EndPoint = new Point(x, bottom)
        };
        fade.GradientStops.Add(new GradientStop(Colors.White, 0));
        fade.GradientStops.Add(new GradientStop(Colors.White, .28));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(153, 255, 255, 255), .66));
        fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));

        dc.PushOpacityMask(fade);
        var colors = WaterColors(peak, phase, false);
        var reflected = Surface(x, bottom, width, height, peak, phase, true, null);
        dc.PushOpacity(.42);
        dc.DrawGeometry(colors, null, reflected);
        dc.Pop();

        var crest = new StreamGeometry();
        var surface = Surface(x, bottom, width, height, peak, phase, false, crest);
        dc.DrawGeometry(colors, null, surface);
        dc.DrawGeometry(null, new Pen(WaterColors(peak, phase, true), .85), crest);
        dc.Pop();
    }

    private StreamGeometry Surface(double x, double bottom, double width, double height, double peak,
                                   double phase, bool reflection, StreamGeometry crest)
    {
        var shape = new StreamGeometry();
        using (var fill = shape.Open())
        using (var edge = crest == null ? null : crest.Open())
        {
            const int steps = 64;
            for (int i = 0; i <= steps; i++)
            {
                double u = (double)i / steps;
                double cycle = 2 * Math.PI * wave.Cycles * u + wave.Offset;
                double tide = Math.Cos(cycle + phase + (reflection ? 1.35 : 0));
                double harmonic = Math.Sin(2 * cycle + 2 * phase) * wave.Harmonic;
                double fromPointer = (u - peak) * 3.2;
                double pull = Math.Exp(-fromPointer * fromPointer) * (.17 + (1 - magnet.Y) * .11);
                double slosh = resizeDisplacement * Math.Cos(Math.PI * u) * 1.4;
                double rise = (reflection ? .64 : .53) + .22 * wave.Lift * (tide + harmonic) + pull + slosh;
                double compactEdge = Math.Pow(Math.Sin(Math.PI * u), .55);
                double waterline = Clamp(rise, .20, .92) * Mix(compactEdge, 1, spread);
                var point = new Point(x + u * width, bottom - height * waterline);
                if (i == 0)
                {
                    fill.BeginFigure(point, true, true);
                    if (edge != null) edge.BeginFigure(point, false, false);
                }
                else
                {
                    fill.LineTo(point, true, true);
                    if (edge != null) edge.LineTo(point, true, true);
                }
            }

            fill.LineTo(new Point(x + width, bottom), true, false);
            fill.LineTo(new Point(x, bottom), true, false);
        }
        return shape;
    }

    private Brush WaterColors(double peak, double phase, bool highlight)
    {
        double amber = Clamp(Mix(.48, peak, .45) - wave.Hue + .065 * Math.Sin(phase), .24, .76);
        byte alpha = highlight ? (byte)192 : (byte)232;
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 246, 48, 69), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 255, 132, 62), amber * .58));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 255, 209, 113), amber));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 181, 232, 102), Mix(amber, 1, .52)));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 59, 224, 142), 1));
        if (highlight) brush.Opacity = .75;
        return brush;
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
}
