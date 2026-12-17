using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

using WinProvision.Gui.Shared.Controls.Settings;

namespace WinProvision.Gui.Features.Settings.Pages;

public partial class GeneralPage : SettingsLayout
{
    public GeneralPage()
    {
        InitializeComponent();
    }

    private static readonly FilePickerFileType Json = new("JSON") { Patterns = ["*.json"] };

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel model || TopLevel.GetTopLevel(this) is not { } top)
            return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = [Json] });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            await model.ImportSettingsAsync(path);
    }

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel model || TopLevel.GetTopLevel(this) is not { } top)
            return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "winprovision-settings.json",
            FileTypeChoices = [Json],
        });
        if (file?.TryGetLocalPath() is { } path)
            await model.ExportSettingsAsync(path);
    }

    private async void Reset_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel model)
            await model.ResetSettingsAsync();
    }
}
