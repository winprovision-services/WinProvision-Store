// Porte adaptado de UniGetUI.Avalonia.Views.SoftwarePages.PackageBundlesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-43).
// Mesma barra de ferramentas, menu de botão e menu de contexto, ligados ao motor do WinProvision Store.
using WinProvision.Platform.Localization;
using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Bundles;

public sealed class BundlesSoftwarePage : AbstractPackagesPage
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Icons/Symbols/";
    private static string Title => Localizer.T("Package collection");

    private readonly BundlesService _service;

    public BundlesSoftwarePage(BundlesService service) : base(CreateData(service))
    {
        _service = service;
    }

    private static PackagesPageData CreateData(BundlesService service) => new()
    {
        PageName = "Bundles",
        PageTitle = Title,
        IconName = "collections_20_regular.svg",
        DisableAutomaticPackageLoadOnStart = true,
        DisableReload = true,
        DisableSuggestedResultsRadio = true,
        PackagesAreCheckedByDefault = false,
        LoadRows = (_, _) => Task.FromResult(service.Rows),
        NoPackages_ImageName = "caixa-vazia.png",
        NoPackages_BackgroundText = Localizer.T("Add packages or open an existing package collection"),
        NoPackages_SubtitleText_Base = Localizer.T("The current collection has no packages. Add some to get started"),
        MainSubtitle_StillLoading = Localizer.T("Loading packages"),
        NoMatches_BackgroundText = Localizer.T("No results match the criteria"),
    };

    protected override PageRecipe CreateRecipe() => new()
    {
        MainButton = new("arrow_import_20_regular.svg", Localizer.T("Install selection"), () => InstallAsync(CheckedRows()))
        {
            Menu =
            [
                new(Localizer.T("Install as administrator"), () => InstallAsync(CheckedRows(), elevated: true)),
                new(Localizer.T("Interactive installation"), () => InstallAsync(CheckedRows(), interactive: true)),
                new(Localizer.T("Skip integrity checks (bundles)"), () => InstallAsync(CheckedRows(), skipHash: true)),
                MainMenuItem.Separator,
                new(Localizer.T("Download selected installers"), () => DownloadAsync(CheckedRows().Where(CanDownload).ToList())),
            ],
        },
        Toolbar =
        [
            ToolbarItem.Separator,
            new("collections_add_20_regular.svg", Localizer.T("New")) { Run = () => _ = NewAsync() },
            new("folder_open_16_regular.svg", Localizer.T("Open")) { Run = () => _ = AskOpenAsync() },
            // Diferente do UniGetUI: coleção vazia não tem o que exportar. Vale a coleção inteira, não o filtro da busca.
            new(Symbols + "arrow_download_20_regular.svg", Localizer.T("Save as"))
                { Run = () => _ = SaveAsync(), CanExecute = () => _service.Rows.Count > 0 },
            new("code_20_regular.svg", Localizer.T("Create .ps1 script"))
                { Run = () => _ = CreateScriptAsync(), CanExecute = () => _service.Rows.Count > 0 },
            ToolbarItem.Separator,
            new("dismiss_16_regular.svg", Localizer.T("Remove selection from the collection"))
                { Run = () => Remove(CheckedRows()), CanExecute = () => HasCheckedPackages },
            ToolbarItem.Separator,
            new(Symbols + "info_20_regular.svg", Localizer.T("Package details"))
                { Run = () => _ = ShowDetailsAsync(), CanExecute = () => HasSelectedItem, ShowLabel = false },
        ],
        // Mesmos itens e ordem do UniGetUI.
        RowMenu =
        [
            new("Instalar", "arrow_import_20_regular.svg", () => InstallAsync(Focused())) { Shortcut = MainActionShortcut, IsEnabled = IsValid },
            RowMenuItem.Separator,
            new(Localizer.T("Installation options"), Symbols + "options_20_regular.svg", () => ShowOptionsAsync(SelectedItem))
                { Shortcut = OptionsShortcut, IsEnabled = IsValid },
            RowMenuItem.Separator,
            new(Localizer.T("Install as administrator"), Symbols + "shield_20_regular.svg", () => InstallAsync(Focused(), elevated: true))
                { IsEnabled = SupportsAdmin },
            new(Localizer.T("Interactive installation"), Symbols + "cursor_click_20_regular.svg", () => InstallAsync(Focused(), interactive: true))
                { IsEnabled = SupportsAdmin },
            new(Localizer.T("Skip hash check (bundles)"), Symbols + "shield_error_20_regular.svg", () => InstallAsync(Focused(), skipHash: true))
                { IsEnabled = package => IsValid(package) && package.Identity.ProviderId == "winget" },
            new(Localizer.T("Download installer"), Symbols + "arrow_download_20_regular.svg", () => DownloadAsync(Focused()))
                { IsEnabled = CanDownload },
            RowMenuItem.Separator,
            new(Localizer.T("Remove from list"), "dismiss_16_regular.svg", () =>
            {
                Remove(Focused());
                return Task.CompletedTask;
            }),
            RowMenuItem.Separator,
            new(Localizer.T("Package details"), Symbols + "info_20_regular.svg", ShowDetailsAsync)
                { Shortcut = DetailsShortcut, IsEnabled = IsValid },
        ],
        RowAction = package => InstallAsync([package]),
        Details = DetailsActions,
        Options = ShowOptionsAsync,
    };

    private static bool SupportsAdmin(PackageRow package) =>
        IsValid(package) && package.Identity.ProviderId is "winget" or "chocolatey";

    private PackageDetailsActions? DetailsActions(PackageRow package) => IsValid(package)
        ? new PackageDetailsActions(
            PackageDetailsRole.Install,
            ShowInstallOptions: false,
            RunMainAction: _ => InstallAsync([package]),
            LoadDetails: _service.GetDetailsAsync)
        : null;

    private Task ShowDetailsAsync() => SelectedItem is { } package && DetailsActions(package) is { } actions
        ? PackageDetailsDialog.ShowAsync(this, package, actions)
        : Task.CompletedTask;

    private async Task ShowOptionsAsync(PackageRow? package)
    {
        if (package is null || !IsValid(package))
            return;

        var choice = await InstallOptionsDialog.ShowAsync(this, package, proceedLabel: "Instalar",
            initial: _service.GetOptions(package));
        if (choice is null)
            return;

        _service.SetOptions(package, choice.Options);
        if (choice.Proceed)
            await InstallAsync([package]);
    }

    // ─── Operações da coleção ───────────────────────────────────────────────

    /// <summary>"Adicionar seleção à coleção", vindo de Descobrir e Instalados.</summary>
    public async Task AddAsync(IReadOnlyList<PackageRow> rows)
    {
        _service.Add(rows);
        await ShowRowsAsync();
    }

    /// <summary>Verdadeiro quando não há alterações a perder ou o usuário aceita descartá-las.</summary>
    public async Task<bool> ConfirmDiscardAsync() =>
        !_service.HasChangesToLose || await MessageDialog.ShowAsync(this, Localizer.T("Unsaved changes"),
            Localizer.T("There are unsaved changes in the current collection. Do you want to discard them?"), Localizer.T("Discard changes"));

    public async Task OpenFileAsync(string path)
    {
        byte[] bytes;
        try
        {
            if (new FileInfo(path).Length > BundlesService.MaxBundleBytes)
            {
                await ShowInvalidAsync(Localizer.T("The file exceeds 16 MB."));
                return;
            }

            bytes = await File.ReadAllBytesAsync(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await ShowInvalidAsync(e.Message);
            return;
        }

        await OpenContentAsync(bytes);
    }

    /// <summary>Abre uma coleção já lida (arquivo ou backup da nuvem), com o relatório de segurança.</summary>
    public async Task OpenContentAsync(ReadOnlyMemory<byte> bytes)
    {
        if (!await ConfirmDiscardAsync())
            return;

        var read = await _service.ReadAsync(bytes);
        if (!read.IsSuccess || read.Value is null)
        {
            await ShowInvalidAsync(read.Message ?? "");
            return;
        }

        if (!read.Value.Report.IsEmpty && !await BundleSecurityReportDialog.ShowAsync(this, read.Value.Report))
            return;

        _service.Open(read.Value);
        await ShowRowsAsync();
    }

    private Task<bool> ShowInvalidAsync(string detail) => MessageDialog.ShowAsync(this, Localizer.T("The collection file is not valid"),
        Localizer.T("The collection you tried to open seems invalid. Check the file and try again.") + "\n\n" + detail);

    private async Task ShowRowsAsync()
    {
        ViewModel.TriggerReload();
        await _service.RefreshInstalledAsync(CancellationToken.None);
    }

    private async Task NewAsync()
    {
        if (!await ConfirmDiscardAsync())
            return;

        _service.Clear();
        ViewModel.TriggerReload();
    }

    private void Remove(List<PackageRow> rows)
    {
        _service.Remove(rows);
        ViewModel.TriggerReload();
    }

    private async Task AskOpenAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
            return;

        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(Localizer.T("Package collections")) { Patterns = ["*.ubundle", "*.json"] },
                new FilePickerFileType(Localizer.T("All files")) { Patterns = ["*"] },
            ],
        });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
            await OpenFileAsync(path);
    }

    private Task SaveAsync() => SaveTextAsync(
        Localizer.T("Package collection.ubundle"),
        [
            new FilePickerFileType(Localizer.T("WinProvision Store collection")) { Patterns = ["*.ubundle"] },
            new FilePickerFileType("JSON") { Patterns = ["*.json"] },
        ],
        () => _service.Serialize(),
        Localizer.T("Could not create the collection"),
        _service.MarkSaved);

    private Task CreateScriptAsync() => SaveTextAsync(
        Localizer.T("Installation script.ps1"),
        [new FilePickerFileType(Localizer.T("PowerShell script")) { Patterns = ["*.ps1"] }],
        // Com BOM, para o Windows PowerShell 5.1 ler os acentos.
        () => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(_service.CreateScript())],
        Localizer.T("Could not create the installation script"),
        saved: null);

    // Grava o conteúdo no arquivo escolhido e mostra o arquivo no Explorador, como o UniGetUI.
    private async Task SaveTextAsync(
        string suggestedName,
        FilePickerFileType[] types,
        Func<byte[]> content,
        string errorTitle,
        Action? saved)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
            return;

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
            FileTypeChoices = types,
        });
        if (file?.TryGetLocalPath() is not { } path)
            return;

        try
        {
            await File.WriteAllBytesAsync(path, content());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await MessageDialog.ShowAsync(this, errorTitle, e.Message);
            return;
        }

        saved?.Invoke();
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();
    }

    private async Task InstallAsync(List<PackageRow> rows, bool? elevated = null, bool? interactive = null, bool? skipHash = null)
    {
        if (rows.Count == 0)
            return;

        // O andamento e as falhas aparecem na barra de operações, como no UniGetUI.
        await _service.InstallAsync(rows, CancellationToken.None, elevated, interactive, skipHash);
    }

    private Task DownloadAsync(List<PackageRow> rows) =>
        PackageFileActions.DownloadInstallersAsync(this, rows, _service.DownloadInstallerAsync);

    private static bool IsValid(PackageRow row) => row.State != PackageRowState.Incompatible;

    private static bool CanDownload(PackageRow row) => IsValid(row) && row.Identity.ProviderId == "winget";
}
