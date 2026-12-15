using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Controls;

// The overlays share the viewport's grid cell and never intercept input.
internal static class ScrollEdges
{
    internal const double Radius = 12;

    public static void Configure()
    {
        // Includes lists created in code (dialogs, calendar and file picker).
        Microsoft.Maui.Handlers.ViewHandler.ViewMapper.AppendToMapping(nameof(ScrollEdges), (_, view) =>
        {
            if (view is not (ScrollView or CollectionView) || view is not View viewport)
                return;

            viewport.SizeChanged -= ResizeClip;
            viewport.SizeChanged += ResizeClip;
            ResizeClip(viewport, EventArgs.Empty);
        });
    }

    private static void ResizeClip(object? sender, EventArgs args)
    {
        if (sender is not View { Width: > 0, Height: > 0 } viewport) return;
        viewport.Clip = new RoundRectangleGeometry
        {
            Rect = new Rect(0, 0, viewport.Width, viewport.Height),
            CornerRadius = Radius
        };
    }

    public static void Attach(Grid grid, View viewport, string background = "PageBg", bool horizontal = false)
    {
#if WINDOWS
        var start = Edge(false);
        var end = Edge(true);
        if (viewport is ScrollView scroll)
        {
            void Refresh()
            {
                double offset = horizontal ? scroll.ScrollX : scroll.ScrollY;
                double extent = horizontal ? scroll.ContentSize.Width - scroll.Width : scroll.ContentSize.Height - scroll.Height;
                Update(offset, extent);
            }
            scroll.Scrolled += (_, _) => Refresh();
            scroll.SizeChanged += (_, _) => Refresh();
            scroll.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ScrollView.ContentSize)) Refresh();
            };
        }
        else if (viewport is CollectionView list)
        {
            Microsoft.UI.Xaml.Controls.ScrollViewer? viewer = null;
            void Refresh() => Update(viewer?.VerticalOffset ?? 0, viewer?.ScrollableHeight ?? 0);
            void Changed(object? sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args) => Refresh();
            void Resized(object sender, Microsoft.UI.Xaml.SizeChangedEventArgs args) => Refresh();
            void Disconnect()
            {
                if (viewer == null) return;
                viewer.ViewChanged -= Changed;
                viewer.SizeChanged -= Resized;
                viewer = null;
            }
            list.Loaded += (_, _) =>
            {
                Disconnect();
                if (list.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement root)
                {
                    if (root is Microsoft.UI.Xaml.Controls.Control control) control.ApplyTemplate();
                    viewer = FindViewer(root);
                    if (viewer == null) return;
                    viewer.ViewChanged += Changed;
                    viewer.SizeChanged += Resized;
                    Refresh();
                }
            };
            list.Unloaded += (_, _) => Disconnect();
            list.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CollectionView.ItemsSource))
                    list.Dispatcher.Dispatch(Refresh);
            };
        }

        void Update(double offset, double extent)
        {
            double strength = horizontal ? 0.65 : 1;
            start.Opacity = strength * Math.Clamp(offset / 12, 0, 1);
            end.Opacity = strength * Math.Clamp((extent - offset) / 12, 0, 1);
        }

        Border Edge(bool trailing)
        {
            var alignment = trailing ? LayoutOptions.End : LayoutOptions.Start;
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = horizontal ? new Point(1, 0) : new Point(0, 1)
            };
            var solid = new GradientStop { Offset = trailing ? 1 : 0 };
            var clear = new GradientStop { Offset = trailing ? 0 : 1 };
            brush.GradientStops.Add(trailing ? clear : solid);
            brush.GradientStops.Add(trailing ? solid : clear);
            var edge = new Border
            {
                StrokeShape = new RoundRectangle
                {
                    CornerRadius = horizontal
                        ? (trailing ? new CornerRadius(0, Radius, 0, Radius) : new CornerRadius(Radius, 0, Radius, 0))
                        : (trailing ? new CornerRadius(0, 0, Radius, Radius) : new CornerRadius(Radius, Radius, 0, 0))
                },
                StrokeThickness = 0, InputTransparent = true, Opacity = 0, Background = brush,
                HorizontalOptions = horizontal ? alignment : LayoutOptions.Fill,
                VerticalOptions = horizontal ? LayoutOptions.Fill : alignment,
                WidthRequest = horizontal ? 12 : -1,
                HeightRequest = horizontal ? -1 : 16
            };
            edge.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(View.BackgroundColor) && edge.BackgroundColor is Color color)
                {
                    solid.Color = color;
                    clear.Color = color.WithAlpha(0);
                }
            };
            edge.SetDynamicResource(VisualElement.BackgroundColorProperty, background);
            grid.Add(edge, Grid.GetColumn(viewport), Grid.GetRow(viewport));
            return edge;
        }
#endif
    }

#if WINDOWS
    private static Microsoft.UI.Xaml.Controls.ScrollViewer? FindViewer(Microsoft.UI.Xaml.DependencyObject root)
    {
        if (root is Microsoft.UI.Xaml.Controls.ScrollViewer viewer) return viewer;
        for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindViewer(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }
#endif
}
