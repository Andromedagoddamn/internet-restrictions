using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public sealed class SmoothScroll
{
    private readonly DataGrid grid;
    private readonly Stopwatch frameClock = new Stopwatch();
    private ScrollViewer viewer;
    private Track track;
    private Thumb thumb;
    private double target;
    private double lastOffset;
    private double easingSeconds = 0.08;
    private bool animating;

    private SmoothScroll(DataGrid grid)
    {
        this.grid = grid;
        grid.PreviewMouseWheel += OnMouseWheel;
        grid.Loaded += delegate { grid.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(AttachThumb)); };
        grid.PreviewMouseLeftButtonDown += delegate { AttachThumb(); };
        grid.Unloaded += delegate { Stop(); DetachThumb(); };
    }

    public static void Attach(DataGrid grid)
    {
        new SmoothScroll(grid);
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (viewer == null)
            viewer = FindScrollViewer(grid);
        if (viewer == null || viewer.ScrollableHeight <= 0)
            return;

        if (!animating || Math.Abs(viewer.VerticalOffset - lastOffset) > 1)
            target = viewer.VerticalOffset;
        int lines = SystemParameters.WheelScrollLines;
        if (lines == 0) return;
        double distance = lines < 0 ? viewer.ViewportHeight : lines * grid.RowHeight;
        target = Math.Max(0, Math.Min(viewer.ScrollableHeight, target - e.Delta / 120.0 * distance));
        StartAnimation(0.08);
        e.Handled = true;
    }

    private void AttachThumb()
    {
        var currentViewer = FindScrollViewer(grid);
        if (currentViewer == null) return;
        currentViewer.ApplyTemplate();
        var scrollbar = currentViewer.Template.FindName("PART_VerticalScrollBar", currentViewer) as ScrollBar;
        if (scrollbar == null) return;
        scrollbar.ApplyTemplate();
        var currentTrack = scrollbar.Template.FindName("PART_Track", scrollbar) as Track;
        if (currentTrack == null || currentTrack.Thumb == null || currentTrack.Thumb == thumb) return;

        Stop();
        DetachThumb();
        viewer = currentViewer;
        track = currentTrack;
        thumb = currentTrack.Thumb;
        thumb.DragStarted += OnThumbDragStarted;
        thumb.DragDelta += OnThumbDragDelta;
    }

    private void DetachThumb()
    {
        if (thumb == null) return;
        thumb.DragStarted -= OnThumbDragStarted;
        thumb.DragDelta -= OnThumbDragDelta;
        thumb = null;
        track = null;
    }

    private void OnThumbDragStarted(object sender, DragStartedEventArgs e)
    {
        Stop();
    }

    private void OnThumbDragDelta(object sender, DragDeltaEventArgs e)
    {
        double delta = track.ValueFromDistance(e.HorizontalChange, e.VerticalChange);
        if (Double.IsNaN(delta) || Double.IsInfinity(delta)) return;
        target = Math.Max(0, Math.Min(viewer.ScrollableHeight, viewer.VerticalOffset + delta));
        StartAnimation(0.035);
        e.Handled = true;
    }

    private void StartAnimation(double duration)
    {
        easingSeconds = duration;
        lastOffset = viewer.VerticalOffset;
        if (!animating)
        {
            animating = true;
            frameClock.Restart();
            CompositionTarget.Rendering += Animate;
        }
    }

    private void Animate(object sender, EventArgs e)
    {
        if (Math.Abs(viewer.VerticalOffset - lastOffset) > 1)
        {
            Stop();
            return;
        }
        target = Math.Max(0, Math.Min(viewer.ScrollableHeight, target));
        double remaining = target - viewer.VerticalOffset;
        double elapsed = frameClock.Elapsed.TotalSeconds;
        frameClock.Restart();
        double progress = 1 - Math.Exp(-elapsed / easingSeconds);
        double next = Math.Abs(remaining) < 0.5 ? target : viewer.VerticalOffset + remaining * progress;
        viewer.ScrollToVerticalOffset(next);
        lastOffset = next;
        if (next == target)
            Stop();
    }

    private void Stop()
    {
        if (!animating) return;
        CompositionTarget.Rendering -= Animate;
        frameClock.Stop();
        animating = false;
    }

    private static ScrollViewer FindScrollViewer(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            var scrollViewer = child as ScrollViewer;
            if (scrollViewer != null) return scrollViewer;
            scrollViewer = FindScrollViewer(child);
            if (scrollViewer != null) return scrollViewer;
        }
        return null;
    }
}
