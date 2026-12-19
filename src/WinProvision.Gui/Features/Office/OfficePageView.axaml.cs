using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;

namespace WinProvision.Gui.Features.Office;

public partial class OfficePageView : UserControl
{
    public OfficePageView()
    {
        AvaloniaXamlLoader.Load(this);
        var cards = this.FindControl<StackPanel>("Cards")!;
        // Janela estreita: uma coluna, para o nome e o selo não se apertarem.
        cards.SizeChanged += (_, e) =>
        {
            foreach (var grid in cards.GetVisualDescendants().OfType<UniformGrid>())
                grid.Columns = e.NewSize.Width < 640 ? 1 : 2;
        };
    }
}
