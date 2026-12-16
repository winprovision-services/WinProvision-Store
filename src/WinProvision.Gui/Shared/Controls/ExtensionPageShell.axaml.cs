using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>Molde único das páginas de extensão (BLOCO-87); só o <see cref="ExtraContent"/> muda por página.</summary>
public partial class ExtensionPageShell : UserControl
{
    public static readonly StyledProperty<object?> ExtraContentProperty =
        AvaloniaProperty.Register<ExtensionPageShell, object?>(nameof(ExtraContent));

    public ExtensionPageShell()
    {
        InitializeComponent();
    }

    /// <summary>Com itens próprios, a engrenagem abre um menu; sem eles, vai direto às configurações.</summary>
    private void OnGearClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ExtensionPageViewModelBase model || sender is not Control gear)
            return;

        if (model.MenuActions.Count == 0)
        {
            model.SettingsCommand.Execute(null);
            return;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var action in model.MenuActions)
            menu.Items.Add(new MenuItem { Header = action.Label, Command = action.Command });
        menu.Items.Add(new MenuItem { Header = "Configurações de extensões", Command = model.SettingsCommand });
        menu.ShowAt(gear);
    }

    public object? ExtraContent
    {
        get => GetValue(ExtraContentProperty);
        set => SetValue(ExtraContentProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ExtraContentProperty)
            ExtraHost.Content = change.NewValue;
    }
}
