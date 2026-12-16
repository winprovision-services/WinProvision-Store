using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace WinProvision.Gui.Features.Settings.Pages;

public partial class BackupPage : UserControl
{
    public BackupPage()
    {
        InitializeComponent();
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
