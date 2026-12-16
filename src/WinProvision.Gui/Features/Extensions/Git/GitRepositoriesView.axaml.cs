using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace WinProvision.Gui.Features.Extensions.Git;

public partial class GitRepositoriesView : UserControl
{
    public GitRepositoriesView()
    {
        InitializeComponent();
    }

    private async void AddFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not GitRepositoriesViewModel model || TopLevel.GetTopLevel(this) is not { } top)
            return;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "Pasta de um clone ou que contém clones" });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
            await model.AddFolderAsync(path);
    }
}
