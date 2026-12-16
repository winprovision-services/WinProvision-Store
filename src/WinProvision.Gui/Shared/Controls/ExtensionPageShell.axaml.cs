using Avalonia;
using Avalonia.Controls;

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
