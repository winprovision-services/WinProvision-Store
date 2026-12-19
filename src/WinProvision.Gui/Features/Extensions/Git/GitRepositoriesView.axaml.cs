using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.Git;

public partial class GitRepositoriesView : UserControl
{
    public GitRepositoriesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is GitRepositoriesViewModel model)
                model.PickFolder = () => PickFolderAsync(Localizer.T("Folder of a clone or containing clones"));
        };
    }

    private void OnGearClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not GitRepositoriesViewModel model || sender is not Control gear)
            return;

        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var action in model.MenuActions)
            menu.Items.Add(new MenuItem { Header = action.Label, Command = action.Command });
        menu.Items.Add(new MenuItem { Header = Localizer.T("Extension settings"), Command = model.SettingsCommand });
        menu.ShowAt(gear);
    }

    private async void OnOpenFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is GitRepositoriesViewModel { Selected: { } row })
            await OpenFolderAsync(row.Path);
    }

    internal async Task OpenFolderAsync(string path)
    {
        if (Directory.Exists(path) && TopLevel.GetTopLevel(this) is { } top)
            await top.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path));
    }

    internal async Task<string?> PickFolderAsync(string title)
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return null;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
