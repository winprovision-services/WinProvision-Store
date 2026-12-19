using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

using WinProvision.Gui.Shared.Controls.Settings;

namespace WinProvision.Gui.Features.Settings.Pages;

public partial class BackupPage : SettingsLayout
{
    public BackupPage()
    {
        InitializeComponent();
        CopyCodeButton.Click += async (_, _) =>
        {
            if (DataContext is SettingsViewModel { DeviceUserCode: { } code }
                && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(code);
        };
        OpenGitHubButton.Click += (_, _) => (DataContext as SettingsViewModel)?.OpenGitHub();
        DirectoryCard.ButtonClick += async (_, _) =>
        {
            if (DataContext is not SettingsViewModel model || TopLevel.GetTopLevel(this) is not { } top)
                return;

            var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
            if (folders is [{ } folder] && folder.TryGetLocalPath() is { } path)
                model.LocalDirectoryText = path;
        };
    }
}
