// Porte de DragGhost, EdgeAutoScroller e NavigationDropTargets do UniGetUI.Avalonia.Infrastructure.
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace WinProvision.Gui.Shell.Navigation;

internal interface INavigationDropTarget
{
    ScrollViewer? DropScrollViewer { get; }

    int? UpdateExternalDrop(Point pointInTopLevel);

    void EndExternalDrop();
}

internal static class NavigationDropTargets
{
    public static INavigationDropTarget? At(TopLevel topLevel, Point pointInTopLevel, object source)
        => topLevel.GetVisualsAt(pointInTopLevel, visual => visual.IsVisible && (visual is not IInputElement input || input.IsHitTestVisible))
            .Select(visual => visual.GetSelfAndVisualAncestors().OfType<INavigationDropTarget>().FirstOrDefault())
            .FirstOrDefault(target => target is not null && !ReferenceEquals(target, source));
}

internal sealed class DragGhost
{
    private readonly Control _visual;
    private readonly Point _grabOffset;

    private DragGhost(Control visual, Point grabOffset)
    {
        _visual = visual;
        _grabOffset = grabOffset;
    }

    public static DragGhost? Show(Visual host, Control visual, Point grabOffset)
    {
        if (OverlayLayer.GetOverlayLayer(host) is not { } overlay)
            return null;

        visual.IsHitTestVisible = false;
        overlay.Children.Add(visual);
        return new DragGhost(visual, grabOffset);
    }

    public void Move(PointerEventArgs e)
    {
        if (_visual.GetVisualParent() is not Visual layer)
            return;

        var position = e.GetPosition(layer) - _grabOffset;
        Canvas.SetLeft(_visual, position.X);
        Canvas.SetTop(_visual, position.Y);
    }

    public void Remove() => (_visual.GetVisualParent() as Panel)?.Children.Remove(_visual);
}

internal sealed class EdgeAutoScroller
{
    private const double EdgeSize = 40d;
    private const double MaxStep = 18d;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private readonly Action _scrolled;
    private ScrollViewer? _viewer;
    private double _step;

    public EdgeAutoScroller(Action scrolled)
    {
        _scrolled = scrolled;
        _timer.Tick += (_, _) => Step();
    }

    public void Update(ScrollViewer? viewer, TopLevel topLevel, Point pointInTopLevel)
    {
        _viewer = viewer;
        _step = 0d;
        if (viewer is not null
            && viewer.IsEffectivelyVisible
            && topLevel.TranslatePoint(pointInTopLevel, viewer) is { } point
            && point.X >= 0d && point.X <= viewer.Bounds.Width)
        {
            var height = viewer.Bounds.Height;
            if (point.Y > -EdgeSize && point.Y < EdgeSize)
                _step = -MaxStep * (EdgeSize - Math.Max(point.Y, 0d)) / EdgeSize;
            else if (point.Y > height - EdgeSize && point.Y < height + EdgeSize)
                _step = MaxStep * (Math.Min(point.Y, height) - (height - EdgeSize)) / EdgeSize;
        }

        if (_step == 0d)
            _timer.Stop();
        else if (!_timer.IsEnabled)
            _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
        _viewer = null;
        _step = 0d;
    }

    private void Step()
    {
        if (_viewer is not { } viewer || _step == 0d)
        {
            _timer.Stop();
            return;
        }

        var max = Math.Max(0d, viewer.Extent.Height - viewer.Viewport.Height);
        var offset = Math.Clamp(viewer.Offset.Y + _step, 0d, max);
        if (offset == viewer.Offset.Y)
            return;

        viewer.Offset = new Vector(viewer.Offset.X, offset);
        _scrolled();
    }
}
