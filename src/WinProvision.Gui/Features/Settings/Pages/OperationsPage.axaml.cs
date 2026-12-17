using Avalonia.Controls;
using Avalonia.Platform.Storage;

using WinProvision.Gui.Shared.Controls.Settings;

namespace WinProvision.Gui.Features.Settings.Pages;

public partial class OperationsPage : SettingsLayout
{
    public OperationsPage()
    {
        InitializeComponent();
        DownloadDirectoryCard.ButtonClick += async (_, _) =>
        {
            if (DataContext is not SettingsViewModel model || TopLevel.GetTopLevel(this) is not { } top)
                return;

            var folders = await top.StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { AllowMultiple = false, Title = "Local padrão dos instaladores baixados" });
            if (folders is [{ } folder] && folder.TryGetLocalPath() is { } path)
                model.InstallerDownloadDirectory = path;
        };
        ResetDownloadDirectoryCard.ButtonClick += (_, _) =>
        {
            if (DataContext is SettingsViewModel model)
                model.InstallerDownloadDirectory = string.Empty;
        };
    }
}
