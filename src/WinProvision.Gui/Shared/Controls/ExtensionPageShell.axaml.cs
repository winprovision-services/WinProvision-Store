using WinProvision.Platform.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>Molde único das páginas de extensão (BLOCO-87); só o <see cref="ExtraContent"/> muda por página.</summary>
public partial class ExtensionPageShell : UserControl
{
    public static readonly StyledProperty<object?> ExtraContentProperty =
        AvaloniaProperty.Register<ExtensionPageShell, object?>(nameof(ExtraContent));

    /// <summary>Substitui a linha de resumo e filtros padrão.</summary>
    public static readonly StyledProperty<object?> SummaryContentProperty =
        AvaloniaProperty.Register<ExtensionPageShell, object?>(nameof(SummaryContent));

    /// <summary>Substitui o cartão padrão da lista.</summary>
    public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty =
        AvaloniaProperty.Register<ExtensionPageShell, IDataTemplate?>(nameof(ItemTemplate));

    /// <summary>Põe os botões do cabeçalho na linha abaixo do título.</summary>
    public static readonly StyledProperty<bool> ActionsBelowTitleProperty =
        AvaloniaProperty.Register<ExtensionPageShell, bool>(nameof(ActionsBelowTitle));

    public bool ActionsBelowTitle
    {
        get => GetValue(ActionsBelowTitleProperty);
        set => SetValue(ActionsBelowTitleProperty, value);
    }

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
        menu.Items.Add(new MenuItem { Header = Localizer.T("Extension settings"), Command = model.SettingsCommand });
        menu.ShowAt(gear);
    }

    public object? ExtraContent
    {
        get => GetValue(ExtraContentProperty);
        set => SetValue(ExtraContentProperty, value);
    }

    public object? SummaryContent
    {
        get => GetValue(SummaryContentProperty);
        set => SetValue(SummaryContentProperty, value);
    }

    public IDataTemplate? ItemTemplate
    {
        get => GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ExtraContentProperty)
            ExtraHost.Content = change.NewValue;
        else if (change.Property == SummaryContentProperty)
        {
            SummaryHost.Content = change.NewValue;
            SummaryHost.IsVisible = change.NewValue is not null;
            DefaultSummary.IsVisible = change.NewValue is null;
        }
        else if (change.Property == ItemTemplateProperty && change.NewValue is IDataTemplate template)
            Items.ItemTemplate = template;
        else if (change.Property == ActionsBelowTitleProperty)
        {
            Grid.SetRow(HeaderActions, ActionsBelowTitle ? 1 : 0);
            Grid.SetRow(Gear, ActionsBelowTitle ? 1 : 0);
        }
    }
}
