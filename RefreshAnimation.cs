using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public static class RefreshAnimation
{
    public static void Attach(Window window)
    {
        var root = (Grid)window.FindName("AnimationRoot");
        var scale = new ScaleTransform(1, 1);
        root.LayoutTransform = scale;
        Action resize = delegate
        {
            double value = Math.Max(.85, Math.Min(1.15,
                Math.Min(window.ActualWidth / 1080.0, window.ActualHeight / 700.0)));
            scale.ScaleX = value;
            scale.ScaleY = value;
        };
        window.SizeChanged += (sender, e) => resize();
        window.Loaded += (sender, e) => resize();
    }
}
