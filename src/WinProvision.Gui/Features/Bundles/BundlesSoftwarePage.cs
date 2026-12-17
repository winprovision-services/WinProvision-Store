// Porte adaptado de UniGetUI.Avalonia.Views.SoftwarePages.PackageBundlesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-43).
// Mesma barra de ferramentas, menu de botão e menu de contexto, ligados ao motor do WinProvision Store.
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
    private const string Symbols = "avares://WinProvision.Gui/Assets/Symbols/";
    private const string Title = "Coleção de Pacotes";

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
        NoPackages_BackgroundText = "Adicione pacotes ou abra uma coleção de pacotes existente",
        NoPackages_SubtitleText_Base = "A coleção atual não tem pacotes. Adicione alguns para começar",
        MainSubtitle_StillLoading = "Carregando pacotes",
        NoMatches_BackgroundText = "Nenhum resultado corresponde aos critérios",
    };

    protected override PageRecipe CreateRecipe() => new()
    {
        MainButton = new("arrow_import_20_regular.svg", "Instalar seleção", () => InstallAsync(CheckedRows()))
        {
            Menu =
            [
                new("Instalar como administrador", () => InstallAsync(CheckedRows(), elevated: true)),
                new("Instalação interativa", () => InstallAsync(CheckedRows(), interactive: true)),
                new("Pular verificações de integridade", () => InstallAsync(CheckedRows(), skipHash: true)),
                MainMenuItem.Separator,
                new("Baixar instaladores selecionados", () => DownloadAsync(CheckedRows().Where(CanDownload).ToList())),
            ],
        },
        Toolbar =
        [
            ToolbarItem.Separator,
            new("collections_add_20_regular.svg", "Novo") { Run = () => _ = NewAsync() },
            new("folder_open_16_regular.svg", "Abrir") { Run = () => _ = AskOpenAsync() },
            // Diferente do UniGetUI: coleção vazia não tem o que exportar. Vale a coleção inteira, não o filtro da busca.
            new(Symbols + "arrow_download_20_regular.svg", "Salvar como")
                { Run = () => _ = SaveAsync(), CanExecute = () => _service.Rows.Count > 0 },
            new("code_20_regular.svg", "Criar script .ps1")
                { Run = () => _ = CreateScriptAsync(), CanExecute = () => _service.Rows.Count > 0 },
            ToolbarItem.Separator,
            new("dismiss_16_regular.svg", "Remover seleção da coleção")
                { Run = () => Remove(CheckedRows()), CanExecute = () => HasCheckedPackages },
            ToolbarItem.Separator,
            new(Symbols + "info_20_regular.svg", "Detalhes do pacote")
                { Run = () => _ = ShowDetailsAsync(), CanExecute = () => HasSelectedItem, ShowLabel = false },
        ],
        // Mesmos itens e ordem do UniGetUI.
        RowMenu =
        [
            new("Instalar", "arrow_import_20_regular.svg", () => InstallAsync(Focused())) { Shortcut = MainActionShortcut, IsEnabled = IsValid },
            RowMenuItem.Separator,
            new("Opções de instalação", Symbols + "options_20_regular.svg", () => ShowOptionsAsync(SelectedItem))
                { Shortcut = OptionsShortcut, IsEnabled = IsValid },
            RowMenuItem.Separator,
            new("Instalar como administrador", Symbols + "shield_20_regular.svg", () => InstallAsync(Focused(), elevated: true))
                { IsEnabled = SupportsAdmin },
            new("Instalação interativa", Symbols + "cursor_click_20_regular.svg", () => InstallAsync(Focused(), interactive: true))
                { IsEnabled = SupportsAdmin },
            new("Pular verificação de hash", Symbols + "shield_error_20_regular.svg", () => InstallAsync(Focused(), skipHash: true))
                { IsEnabled = package => IsValid(package) && package.Identity.ProviderId == "winget" },
            new("Baixar instalador", Symbols + "arrow_download_20_regular.svg", () => DownloadAsync(Focused()))
                { IsEnabled = CanDownload },
            RowMenuItem.Separator,
            new("Remover da lista", "dismiss_16_regular.svg", () =>
            {
                Remove(Focused());
                return Task.CompletedTask;
            }),
            RowMenuItem.Separator,
            new("Detalhes do pacote", Symbols + "info_20_regular.svg", ShowDetailsAsync)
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
        !_service.HasChangesToLose || await MessageDialog.ShowAsync(this, "Alterações não salvas",
            "Há alterações não salvas na coleção atual. Deseja descartá-las?", "Descartar alterações");

    public async Task OpenFileAsync(string path)
    {
        byte[] bytes;
        try
        {
            if (new FileInfo(path).Length > BundlesService.MaxBundleBytes)
            {
                await ShowInvalidAsync("O arquivo excede 16 MB.");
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

    private Task<bool> ShowInvalidAsync(string detail) => MessageDialog.ShowAsync(this, "A coleção de pacotes não é válida",
        "A coleção que você tentou abrir parece inválida. Verifique o arquivo e tente novamente.\n\n" + detail);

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
                new FilePickerFileType("Coleções de pacotes") { Patterns = ["*.ubundle", "*.json"] },
                new FilePickerFileType("Todos os arquivos") { Patterns = ["*"] },
            ],
        });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
            await OpenFileAsync(path);
    }

    private Task SaveAsync() => SaveTextAsync(
        "Coleção de pacotes.ubundle",
        [
            new FilePickerFileType("Coleção do WinProvision Store") { Patterns = ["*.ubundle"] },
            new FilePickerFileType("JSON") { Patterns = ["*.json"] },
        ],
        () => _service.Serialize(),
        "Não foi possível criar a coleção",
        _service.MarkSaved);

    private Task CreateScriptAsync() => SaveTextAsync(
        "Script de instalação.ps1",
        [new FilePickerFileType("Script do PowerShell") { Patterns = ["*.ps1"] }],
        // Com BOM, para o Windows PowerShell 5.1 ler os acentos.
        () => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(_service.CreateScript())],
        "Não foi possível criar o script de instalação",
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
