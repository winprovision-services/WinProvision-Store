using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>
/// Barra de ferramentas horizontal. Os itens que não cabem na largura são movidos para
/// <see cref="OverflowedItems"/> (recolhidos a largura zero) e o botão <see cref="OverflowControl"/>
/// aparece para abrir o menu com eles. Quando há overflow, pede para recolher os rótulos.
/// </summary>
public sealed class ToolbarOverflowPanel : Panel
{
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<ToolbarOverflowPanel, double>(nameof(Spacing));

    /// <summary>
    /// Folga de largura exigida para mostrar os rótulos de novo depois de recolhê-los. Sem ela, recolher
    /// os rótulos libera espaço, o overflow some, os rótulos voltam e a barra alterna sem parar
    /// (a UI trava, com CPU alta, ao abrir uma página cuja barra fica no limite de largura).
    /// </summary>
    private const double LabelExpandMargin = 80;

    private readonly List<Control> _overflowed = [];
    private bool _labelsCollapsed;
    private double _widthAtLabelCollapse;

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public Control? OverflowControl { get; set; }

    public Action<bool>? LabelCollapseRequested { get; set; }

    public IReadOnlyList<Control> OverflowedItems => _overflowed;

    private IEnumerable<Control> Items => Children.Where(c => !ReferenceEquals(c, OverflowControl));

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0;
        double height = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            if (ReferenceEquals(child, OverflowControl)) continue;
            width += child.DesiredSize.Width + Spacing;
            height = Math.Max(height, child.DesiredSize.Height);
        }

        if (width > 0) width -= Spacing;
        double resultWidth = double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width);
        return new Size(resultWidth, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var items = Items.ToList();
        double total = items.Sum(c => c.DesiredSize.Width + Spacing);
        bool overflow = OverflowControl is not null && total - Spacing > finalSize.Width;
        double budget = overflow
            ? finalSize.Width - (OverflowControl!.DesiredSize.Width + Spacing)
            : finalSize.Width;

        _overflowed.Clear();
        double x = 0;
        foreach (var child in items)
        {
            double w = child.DesiredSize.Width;
            if (overflow && x + w > budget)
            {
                _overflowed.Add(child);
                child.Arrange(new Rect(0, 0, 0, finalSize.Height));
                continue;
            }

            child.Arrange(new Rect(x, 0, w, finalSize.Height));
            x += w + Spacing;
        }

        if (OverflowControl is not null)
        {
            if (overflow)
                OverflowControl.Arrange(new Rect(x, 0, OverflowControl.DesiredSize.Width, finalSize.Height));
            else
                OverflowControl.Arrange(new Rect(0, 0, 0, finalSize.Height));
        }

        // Histerese: recolhe ao estourar; só volta a mostrar os rótulos com folga em relação à largura
        // em que foram recolhidos.
        bool collapse = overflow && !_labelsCollapsed;
        bool expand = !overflow && _labelsCollapsed
            && finalSize.Width >= _widthAtLabelCollapse + LabelExpandMargin;
        if (collapse || expand)
        {
            _labelsCollapsed = collapse;
            if (collapse)
                _widthAtLabelCollapse = finalSize.Width;
            var callback = LabelCollapseRequested;
            bool requested = collapse;
            if (callback is not null)
                Dispatcher.UIThread.Post(() => callback(requested));
        }

        return finalSize;
    }
}
