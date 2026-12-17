// Ações de arquivo comuns às páginas de pacotes (equivalentes a DownloadSelectedAsync e ExportPackagesToCsvAsync do UniGetUI, MIT — Martí Climent).
using WinProvision.Platform.Localization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public static class PackageFileActions
{
    /// <summary>Pasta padrão de "Baixar instalador" (Operações de pacotes); ligada na inicialização. Nula = sempre perguntar.</summary>
    public static Func<Task<string?>>? ConfiguredDirectory { get; set; }

    /// <summary>Usa a pasta configurada, se houver; do contrário abre o seletor de pasta.</summary>
    public static async Task<string?> ChooseDirectoryAsync(IStorageProvider storage, string title)
    {
        if (ConfiguredDirectory is { } configured && await configured() is { } directory)
            return directory;

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public static async Task DownloadInstallersAsync(
        Control anchor,
        IReadOnlyList<PackageRow> packages,
        Func<PackageIdentity, string, CancellationToken, Task<OperationResult>> download)
    {
        var storage = TopLevel.GetTopLevel(anchor)?.StorageProvider;
        if (packages.Count == 0 || storage is null)
            return;

        var directory = await ChooseDirectoryAsync(storage, Localizer.T("Download installer"));
        if (directory is null)
            return;

        var failures = new List<string>();
        foreach (var package in packages)
        {
            var result = await download(package.Identity, directory, CancellationToken.None);
            if (!result.IsSuccess)
                failures.Add($"{package.Name}: {result.Message ?? result.ErrorCode.ToString()}");
        }

        if (failures.Count > 0)
            await MessageDialog.ShowAsync(anchor, Localizer.T("Download installer"), string.Join("\n", failures));
    }

    public static async Task ExportCsvAsync(Control anchor, IReadOnlyList<PackageRow> rows, string suggestedName)
    {
        var storage = TopLevel.GetTopLevel(anchor)?.StorageProvider;
        if (storage is null)
            return;

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Localizer.T("Export to CSV"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
        });
        if (file is null)
            return;

        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(PackageCsvWriter.Build(rows));
        try
        {
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await MessageDialog.ShowAsync(anchor, Localizer.T("Export to CSV"), string.Format(Localizer.T("Could not write the file: {0}"), e.Message));
        }
    }
}
