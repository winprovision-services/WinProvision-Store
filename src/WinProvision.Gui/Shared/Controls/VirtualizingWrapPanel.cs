using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>
/// Grade de células de tamanho fixo que só cria os cartões visíveis (mais uma linha de folga acima e abaixo) e
/// reaproveita os que saem da tela. O <see cref="WrapPanel"/> criava um cartão por resultado.
/// </summary>
public sealed class VirtualizingWrapPanel : VirtualizingPanel
{
    public static readonly StyledProperty<double> ItemWidthProperty =
        AvaloniaProperty.Register<VirtualizingWrapPanel, double>(nameof(ItemWidth), double.NaN);

    public static readonly StyledProperty<double> ItemHeightProperty =
        AvaloniaProperty.Register<VirtualizingWrapPanel, double>(nameof(ItemHeight), 100);

    private readonly SortedDictionary<int, Control> _realized = [];
    private readonly Stack<Control> _recycled = new();
    private Rect _viewport;
    private int _columns = 1;

    static VirtualizingWrapPanel() =>
        AffectsMeasure<VirtualizingWrapPanel>(ItemWidthProperty, ItemHeightProperty);

    public VirtualizingWrapPanel() => EffectiveViewportChanged += OnViewportChanged;

    public double ItemWidth
    {
        get => GetValue(ItemWidthProperty);
        set => SetValue(ItemWidthProperty, value);
    }

    public double ItemHeight
    {
        get => GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    /// <summary>Intervalo <c>[First, End)</c> dos itens que cruzam a área visível, com uma linha de folga.</summary>
    public static (int First, int End) VisibleRange(int count, int columns, double itemHeight, double top, double bottom)
    {
        if (count <= 0 || columns <= 0 || itemHeight <= 0 || bottom <= top)
            return (0, 0);

        var firstRow = Math.Max(0, (int)Math.Floor(top / itemHeight) - 1);
        var endRow = Math.Max(0, (int)Math.Ceiling(bottom / itemHeight) + 1);
        var first = (int)Math.Min(count, (long)firstRow * columns);
        return (first, (int)Math.Min(count, (long)endRow * columns));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = CellWidth(availableSize.Width);
        _columns = double.IsFinite(availableSize.Width) ? Math.Max(1, (int)((availableSize.Width + 0.5) / width)) : 1;

        var (first, end) = VisibleRange(Items.Count, _columns, ItemHeight, _viewport.Top, _viewport.Bottom);
        foreach (var index in _realized.Keys.Where(index => index < first || index >= end).ToArray())
            Recycle(index);

        var cell = new Size(width, ItemHeight);
        for (var index = first; index < end; index++)
            (_realized.TryGetValue(index, out var control) ? control : Realize(index)).Measure(cell);

        var rows = (Items.Count + _columns - 1) / _columns;
        return new Size(_columns * width, rows * ItemHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = CellWidth(finalSize.Width);
        foreach (var (index, control) in _realized)
            control.Arrange(CellBounds(index, width));

        return finalSize;
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(items, e);
        foreach (var index in _realized.Keys.ToArray())
            Recycle(index);

        InvalidateMeasure();
    }

    protected override Control? ScrollIntoView(int index)
    {
        if (index < 0 || index >= Items.Count)
            return null;

        var control = _realized.TryGetValue(index, out var existing) ? existing : Realize(index);
        var width = CellWidth(Bounds.Width);
        control.Measure(new Size(width, ItemHeight));
        control.Arrange(CellBounds(index, width));
        control.BringIntoView();
        return control;
    }

    protected override Control? ContainerFromIndex(int index) => _realized.GetValueOrDefault(index);

    protected override int IndexFromContainer(Control container)
    {
        foreach (var (index, control) in _realized)
        {
            if (ReferenceEquals(control, container))
                return index;
        }

        return -1;
    }

    protected override IEnumerable<Control>? GetRealizedContainers() => _realized.Values;

    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        var current = from is Control control ? IndexFromContainer(control) : -1;
        var target = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => Items.Count - 1,
            NavigationDirection.Left or NavigationDirection.Previous => current - 1,
            NavigationDirection.Right or NavigationDirection.Next => current + 1,
            NavigationDirection.Up => current - _columns,
            NavigationDirection.Down => current + _columns,
            _ => -1,
        };

        return ScrollIntoView(target);
    }

    private double CellWidth(double available) =>
        ItemWidth > 0 ? ItemWidth : double.IsFinite(available) && available > 0 ? available : 1;

    private Rect CellBounds(int index, double width) =>
        new(index % _columns * width, index / _columns * ItemHeight, width, ItemHeight);

    private Control Realize(int index)
    {
        var generator = ItemContainerGenerator!;
        var item = Items[index];
        var needsContainer = generator.NeedsContainer(item, index, out var recycleKey);

        Control control;
        if (!needsContainer)
        {
            control = (Control)item!;
            AddInternalChild(control);
        }
        else if (_recycled.TryPop(out var reused))
        {
            control = reused;
            control.IsVisible = true;
        }
        else
        {
            control = generator.CreateContainer(item, index, recycleKey);
            AddInternalChild(control);
        }

        generator.PrepareItemContainer(control, item, index);
        generator.ItemContainerPrepared(control, item, index);
        _realized[index] = control;
        return control;
    }

    private void Recycle(int index)
    {
        var control = _realized[index];
        _realized.Remove(index);
        ItemContainerGenerator?.ClearItemContainer(control);
        control.IsVisible = false;
        _recycled.Push(control);
    }

    private void OnViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        _viewport = e.EffectiveViewport;
        InvalidateMeasure();
    }
}
