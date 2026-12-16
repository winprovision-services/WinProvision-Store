using Avalonia;
using Avalonia.Controls;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>
/// Barra de ferramentas horizontal. Os itens mantêm os rótulos; os que não cabem na largura vão para
/// <see cref="OverflowedItems"/> e o botão <see cref="OverflowControl"/> aparece para abrir o menu com eles.
/// </summary>
public sealed class ToolbarOverflowPanel : Panel
{
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<ToolbarOverflowPanel, double>(nameof(Spacing));

    // Fora da área visível: um botão com largura própria continuaria desenhado por cima do primeiro item
    // se fosse apenas arranjado com largura zero.
    private static readonly Point Hidden = new(-10000, 0);

    private readonly List<Control> _overflowed = [];

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public Control? OverflowControl { get; set; }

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
        // Depois do primeiro item que não cabe, todos os seguintes vão para o menu: a ordem é mantida.
        bool full = false;
        Control? trailingSeparator = null;
        double trailingSeparatorX = 0;
        foreach (var child in items)
        {
            double w = child.DesiredSize.Width;
            full |= overflow && x + w > budget;
            if (full)
            {
                _overflowed.Add(child);
                child.Arrange(new Rect(Hidden, child.DesiredSize));
                continue;
            }

            child.Arrange(new Rect(x, 0, w, finalSize.Height));
            trailingSeparator = child is Separator ? child : null;
            trailingSeparatorX = x;
            x += w + Spacing;
        }

        // Um separador sem nada depois dele não fica ao lado do botão "···".
        if (full && trailingSeparator is not null)
        {
            trailingSeparator.Arrange(new Rect(Hidden, trailingSeparator.DesiredSize));
            x = trailingSeparatorX;
        }

        if (OverflowControl is not null)
        {
            if (overflow)
                OverflowControl.Arrange(new Rect(x, 0, OverflowControl.DesiredSize.Width, finalSize.Height));
            else
                OverflowControl.Arrange(new Rect(Hidden, OverflowControl.DesiredSize));
        }

        return finalSize;
    }
}
