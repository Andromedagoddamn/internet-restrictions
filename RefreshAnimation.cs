using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

public sealed class RefreshAnimation : Adorner
{
    private readonly Window window;
    private readonly FrameworkElement refresh;
    private FrameworkElement target;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private TimeSpan previous;
    private Point position;
    private bool positioned;
    private double kind;
    private double currentKind;
    private bool running;

    private RefreshAnimation(UIElement adorned, Window owner) : base(adorned)
    {
        window = owner;
        refresh = (FrameworkElement)owner.FindName("RefreshButton");
        target = refresh;
        IsHitTestVisible = false;
        ClipToBounds = true;
        owner.PreviewMouseMove += OnMouseMove;
        owner.MouseLeave += delegate { SetTarget(refresh, 0); };
        owner.StateChanged += delegate { UpdateRendering(); };
        owner.IsVisibleChanged += delegate { UpdateRendering(); };
        owner.Closed += delegate { Stop(); SystemParameters.StaticPropertyChanged -= SettingsChanged; };
        SystemParameters.StaticPropertyChanged += SettingsChanged;
        UpdateRendering();
    }

    public static void Attach(Window window)
    {
        window.Loaded += delegate {
            var root = window.Content as UIElement;
            var layer = root == null ? null : AdornerLayer.GetAdornerLayer(root);
            if (layer != null) layer.Add(new RefreshAnimation(root, window));
        };
    }

    private void SettingsChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "ClientAreaAnimation") UpdateRendering();
    }

    private void UpdateRendering()
    {
        bool shouldRun = window.IsVisible && window.WindowState != WindowState.Minimized && SystemParameters.ClientAreaAnimation;
        if (shouldRun && !running) { previous = clock.Elapsed; CompositionTarget.Rendering += RenderFrame; running = true; }
        else if (!shouldRun) { Stop(); InvalidateVisual(); }
    }

    private void Stop()
    {
        if (running) { CompositionTarget.Rendering -= RenderFrame; running = false; }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        DependencyObject node = e.OriginalSource as DependencyObject;
        while (node != null && node != window)
        {
            var cell = node as DataGridCell;
            if (cell != null) { SetTarget(cell, 4 + (cell.Column == null ? 0 : cell.Column.DisplayIndex)); return; }
            var element = node as FrameworkElement;
            if (element != null)
            {
                if (element.Name == "SearchBox") { SetTarget(element, 1); return; }
                if (element.Name == "RefreshButton") { SetTarget(element, 0); return; }
                if (element.Name == "AllowButton") { SetTarget(element, 2); return; }
                if (element.Name == "BlockButton") { SetTarget(element, 3); return; }
            }
            var visual = node as Visual;
            node = visual != null ? VisualTreeHelper.GetParent(visual) : LogicalTreeHelper.GetParent(node);
        }
        SetTarget(refresh, 0);
    }

    private void SetTarget(FrameworkElement element, double shape)
    {
        if (!element.IsVisible) return;
        target = element; kind = shape;
        if (!SystemParameters.ClientAreaAnimation) InvalidateVisual();
    }

    private Point Destination()
    {
        try {
            if (target == null || !target.IsVisible || target.ActualWidth <= 0) target = refresh;
            Point p = target.TranslatePoint(new Point(target.ActualWidth / 2, target.ActualHeight / 2), this);
            if (kind >= 4) p = target.TranslatePoint(new Point(Math.Min(22, target.ActualWidth / 2), target.ActualHeight / 2), this);
            return p;
        } catch (InvalidOperationException) { return position; }
    }

    private void RenderFrame(object sender, EventArgs e)
    {
        TimeSpan now = clock.Elapsed;
        double dt = Math.Min(.1, Math.Max(0, (now - previous).TotalSeconds)); previous = now;
        Point dest = Destination();
        if (!positioned) { position = dest; positioned = true; }
        double blend = 1 - Math.Exp(-dt * 8);
        position += (dest - position) * blend;
        currentKind += (kind - currentKind) * (1 - Math.Exp(-dt * 5));
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!positioned) { position = Destination(); positioned = true; }
        double t = SystemParameters.ClientAreaAnimation ? clock.Elapsed.TotalSeconds : 0;
        double shape = currentKind;
        double radius = 8 + 2 * Math.Sin(t * 1.7 + shape);
        double angle = t * (1.0 + .11 * shape);
        dc.PushTransform(new TranslateTransform(position.X, position.Y));
        dc.PushOpacity(.78);
        for (int i = 0; i < 3; i++)
        {
            double a = angle + i * 2.094 + shape * .55;
            double spread = radius + i * 2;
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open()) {
                Point start = new Point(Math.Cos(a) * spread, Math.Sin(a) * spread * .65);
                ctx.BeginFigure(start, false, false);
                ctx.BezierTo(new Point(Math.Cos(a + .8) * (spread + 8), Math.Sin(a + .8) * (spread + 5)),
                    new Point(Math.Cos(a + 1.7 + .2 * Math.Sin(t)) * (spread + 3), Math.Sin(a + 1.7) * (spread + 4)),
                    new Point(Math.Cos(a + 2.5) * spread * .6, Math.Sin(a + 2.5) * spread * .6), true, false);
            }
            geometry.Freeze();
            var brush = new LinearGradientBrush(Color.FromRgb(255, 65, 66), Color.FromRgb(67, 239, 133), new Point(0, 0), new Point(1, 1));
            brush.GradientStops.Insert(1, new GradientStop(Color.FromRgb(255, 190, 60), .5));
            brush.Freeze();
            var pen = new Pen(brush, 2.4 + .7 * Math.Sin(t * 2 + i + shape)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }
        dc.Pop(); dc.Pop();
    }
}
