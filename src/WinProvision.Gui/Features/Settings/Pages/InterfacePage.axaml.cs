using Avalonia.Controls;

using WinProvision.Gui.Shared.Controls.Settings;

namespace WinProvision.Gui.Features.Settings.Pages;

public partial class InterfacePage : SettingsLayout
{
    public InterfacePage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not SettingsViewModel model)
                return;

            model.RefreshIconCacheText();
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(SettingsViewModel.KeepRunningInBackground) or nameof(SettingsViewModel.ShowTrayIcon))
                    UpdateBackgroundWarnings(model);
            };
            UpdateBackgroundWarnings(model);
        };
    }

    // Como no UniGetUI: cada cartão explica o que o estado desligado significa.
    private void UpdateBackgroundWarnings(SettingsViewModel model)
    {
        KeepRunningCard.WarningText = Shell.BackgroundMode.KeepRunningWarning(model.KeepRunningInBackground) ?? "";
        TrayIconCard.WarningText = Shell.BackgroundMode.TrayIconWarning(model.KeepRunningInBackground, model.ShowTrayIcon) ?? "";
    }

    private void OpenStartup_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as SettingsViewModel)?.OpenStartupSettings();

    private void ResetNavigation_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as SettingsViewModel)?.ResetNavigationOrder();

    private void ClearIconCache_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (DataContext as SettingsViewModel)?.ClearIconCache();
}
