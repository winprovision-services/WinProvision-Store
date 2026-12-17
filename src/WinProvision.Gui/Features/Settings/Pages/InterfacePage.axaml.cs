using Avalonia.Controls;

using WinProvision.Gui.Shared.Controls.Settings;

namespace WinProvision.Gui.Features.Settings.Pages;

public partial class InterfacePage : SettingsLayout
{
    public InterfacePage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => (DataContext as SettingsViewModel)?.RefreshIconCacheText();
    }

    private void ResetNavigation_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as SettingsViewModel)?.ResetNavigationOrder();

    private void ClearIconCache_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as SettingsViewModel)?.ClearIconCache();
}
