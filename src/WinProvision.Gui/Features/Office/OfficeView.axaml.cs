using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace WinProvision.Gui.Features.Office;

public partial class OfficeView : UserControl
{
    public OfficeView()
    {
        InitializeComponent();
    }

    private async void Download_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not OfficeViewModel model || TopLevel.GetTopLevel(this) is not { } top)
            return;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } folder)
            await model.DownloadAsync(folder);
    }

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not OfficeViewModel model || TopLevel.GetTopLevel(this) is not { } top)
            return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "configuration.xml",
            FileTypeChoices = [new FilePickerFileType("XML") { Patterns = ["*.xml"] }],
        });
        if (file?.TryGetLocalPath() is { } path)
            await model.ExportAsync(path);
    }
}
