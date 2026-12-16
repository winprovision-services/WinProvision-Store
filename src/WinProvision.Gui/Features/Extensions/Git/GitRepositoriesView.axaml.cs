using Avalonia.Platform.Storage;
using Avalonia.Controls;
using Avalonia.Input;

namespace WinProvision.Gui.Features.Extensions.Git;

public partial class GitRepositoriesView : UserControl
{
    public GitRepositoriesView()
    {
        InitializeComponent();
        ContextRequested += OnContextRequested;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is GitRepositoriesViewModel model)
                model.PickFolder = PickFolderAsync;
        };
    }

    /// <summary>Botão direito num clone: tirar da lista (a pasta não é apagada).</summary>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (DataContext is not GitRepositoriesViewModel model
            || e.Source is not Control { DataContext: GitRepositoryRow row } target)
            return;

        var remove = new MenuItem { Header = "Tirar da lista" };
        remove.Click += async (_, _) => await model.RemoveFromListAsync(row);
        new MenuFlyout { Items = { remove } }.ShowAt(target, showAtPointer: true);
        e.Handled = true;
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
