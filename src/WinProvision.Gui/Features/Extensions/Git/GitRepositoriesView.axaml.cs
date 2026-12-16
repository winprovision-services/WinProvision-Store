using Avalonia.Platform.Storage;
using Avalonia.Controls;

namespace WinProvision.Gui.Features.Extensions.Git;

public partial class GitRepositoriesView : UserControl
{
    public GitRepositoriesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is GitRepositoriesViewModel model)
                model.PickFolder = PickFolderAsync;
        };
    }

    private async Task<string?> PickFolderAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return null;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "Pasta de um clone ou que contém clones" });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
