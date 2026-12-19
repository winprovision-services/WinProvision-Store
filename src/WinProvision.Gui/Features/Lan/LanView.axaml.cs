using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace WinProvision.Gui.Features.Lan;

public partial class LanView : UserControl
{
    /// <summary>Abaixo desta largura o painel "Este dispositivo" desce e os cartões ficam em uma coluna.</summary>
    private const double NarrowWidth = 860;

    public LanView()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(DropZone, true);
        DropZone.AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        DropZone.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private LanViewModel? Model => DataContext as LanViewModel;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < NarrowWidth;
        Body.ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 300);
        Body.ColumnSpacing = narrow ? 0 : 16;
        Grid.SetColumn(SidePanel, narrow ? 0 : 1);
        Grid.SetRow(SidePanel, narrow ? 1 : 0);
        if (Cards.ItemsPanelRoot is UniformGrid grid)
            grid.Columns = narrow ? 1 : 2;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Model is not { } model)
            return;

        model.PickFiles = async () =>
        {
            if (TopLevel.GetTopLevel(this) is not { } top)
                return [];

            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = true });
            return LocalPaths(files);
        };
        model.Rebuild();
    }

    private static List<string> LocalPaths(IEnumerable<IStorageItem>? items) =>
        [.. (items ?? []).Select(item => item.TryGetLocalPath()).OfType<string>()];

    private async Task<string?> PickFolderAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return null;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions());
        return LocalPaths(folders).FirstOrDefault();
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (Model is { } model)
            await model.SendPathsAsync(LocalPaths(e.DataTransfer.TryGetFiles()));
    }

    private async void OnFolderClick(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model && await PickFolderAsync() is { } folder)
            await model.SendPathsAsync([folder]);
    }

    private async void OnPasteClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;

        var files = LocalPaths(await clipboard.TryGetFilesAsync());
        if (files.Count > 0)
            await model.SendPathsAsync(files);
        else if (await clipboard.TryGetTextAsync() is { } text)
            await model.SendTextAsync(text);
    }

    private async void OnSendTextClick(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
            await model.SendTextAsync(model.TextToSend);
    }

    private async void OnAddManualClick(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
            await model.AddManualAsync();
    }

    private void OnOpenFolderClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model || string.IsNullOrWhiteSpace(model.ShareDirectory))
            return;

        Directory.CreateDirectory(model.ShareDirectory);
        model.OpenFolder?.Invoke(model.ShareDirectory);
    }

    private async void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model && sender is Control { DataContext: LanItemViewModel item }
            && (item.Source as LanPeerRow ?? model.Peers.FirstOrDefault(p => p.Alias == item.Title)) is { } peer)
            await model.RemoveManualAsync(peer);
    }

    private async void OnPullClick(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model || sender is not Control { DataContext: LanItemViewModel item })
            return;

        var peer = item.Source as LanPeerRow ?? model.Peers.FirstOrDefault(p => p.Alias == item.Title);
        if (peer is not null)
            await LanDialogs.PullAsync(this, model, peer);
    }

    private async void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (Model is { } model)
            await LanDialogs.SettingsAsync(this, model, PickFolderAsync);
    }
}
