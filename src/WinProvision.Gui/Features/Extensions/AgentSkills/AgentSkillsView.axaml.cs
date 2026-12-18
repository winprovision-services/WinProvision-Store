using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

public partial class AgentSkillsView : UserControl
{
    private static readonly FilePickerFileType Json = new("JSON") { Patterns = ["*.json"] };

    public AgentSkillsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not AgentSkillsViewModel model)
                return;

            model.PickProjectFolder = async () =>
            {
                if (TopLevel.GetTopLevel(this) is not { } top)
                    return null;
                var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions());
                return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
            };
            model.PickSourceFolder = async () =>
            {
                if (TopLevel.GetTopLevel(this) is not { } top)
                    return null;
                var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions());
                return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
            };
            model.PickSourceArchive = async () =>
            {
                if (TopLevel.GetTopLevel(this) is not { } top)
                    return null;
                var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    FileTypeFilter = [new FilePickerFileType("ZIP") { Patterns = ["*.zip"] }],
                });
                return files.Count > 0 ? files[0].TryGetLocalPath() : null;
            };
            model.PickPresetToImport = async () =>
            {
                if (TopLevel.GetTopLevel(this) is not { } top)
                    return null;
                var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = [Json] });
                return files.Count > 0 ? files[0].TryGetLocalPath() : null;
            };
            model.PickPresetExport = async name =>
            {
                if (TopLevel.GetTopLevel(this) is not { } top)
                    return null;
                var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    SuggestedFileName = string.Join('_', name.Split(Path.GetInvalidFileNameChars())),
                    DefaultExtension = "json",
                    FileTypeChoices = [Json],
                });
                return file?.TryGetLocalPath();
            };
        };
    }
}
