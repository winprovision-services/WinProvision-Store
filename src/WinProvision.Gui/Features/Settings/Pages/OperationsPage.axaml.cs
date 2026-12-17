using WinProvision.Platform.Localization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

using WinProvision.Gui.Features.Shortcuts;
using WinProvision.Gui.Shared.Controls.Settings;

namespace WinProvision.Gui.Features.Settings.Pages;

public partial class OperationsPage : SettingsLayout
{
    private async Task ManageAsync(ShortcutKind kind)
    {
        if (ShortcutHost.Store is { } store && ShortcutHost.Settings is { } settings)
            await ManageShortcutsDialog.ShowAsync(this, kind, store, settings, ShortcutHost.Folders, ShortcutHost.Relocator);
    }

    public OperationsPage()
    {
        InitializeComponent();
        DownloadDirectoryCard.ButtonClick += async (_, _) =>
        {
            if (DataContext is not SettingsViewModel model || TopLevel.GetTopLevel(this) is not { } top)
                return;

            var folders = await top.StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { AllowMultiple = false, Title = Localizer.T("Default folder for downloaded installers") });
            if (folders is [{ } folder] && folder.TryGetLocalPath() is { } path)
                model.InstallerDownloadDirectory = path;
        };
        ManageDesktopShortcutsCard.ButtonClick += async (_, _) => await ManageAsync(ShortcutKind.Desktop);
        ManageStartMenuShortcutsCard.ButtonClick += async (_, _) => await ManageAsync(ShortcutKind.StartMenu);
        ResetDownloadDirectoryCard.ButtonClick += (_, _) =>
        {
            if (DataContext is SettingsViewModel model)
                model.InstallerDownloadDirectory = string.Empty;
        };
    }
}
