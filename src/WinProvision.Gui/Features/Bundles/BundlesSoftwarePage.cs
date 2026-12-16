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
using WinProvision.Gui.Shared.ViewModels;

namespace WinProvision.Gui.Features.Bundles;

public sealed class BundlesSoftwarePage : AbstractPackagesPage
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Symbols/";
    private const string Title = "Coleção de Pacotes";

    private readonly BundlesService _service;

    // Itens do menu de contexto cujo estado depende do pacote focado. O menu é criado no construtor da base.
    private MenuItem? _menuInstall;
    private MenuItem? _menuOptions;
    private MenuItem? _menuAsAdmin;
    private MenuItem? _menuInteractive;
    private MenuItem? _menuSkipHash;
    private MenuItem? _menuDownload;
    private MenuItem? _menuDetails;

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

    protected override void GenerateToolBar(PackagesPageViewModel vm)
    {
        SetMainButtonState(enabled: true, showDropdown: true);
        SetMainButton("arrow_import_20_regular.svg", "Instalar seleção", () => _ = InstallAsync(CheckedRows()));
        EnableMainButtonWhenPackagesChecked();
        SetMainButtonDropdown(new MenuFlyout
        {
            Items =
            {
                Item("Instalar como administrador", null, () => InstallAsync(CheckedRows(), elevated: true)),
                Item("Instalação interativa", null, () => InstallAsync(CheckedRows(), interactive: true)),
                Item("Pular verificações de integridade", null, () => InstallAsync(CheckedRows(), skipHash: true)),
                new Separator(),
                Item("Baixar instaladores selecionados", null, () => DownloadAsync(CheckedRows().Where(CanDownload).ToList())),
            },
        });

        vm.AddToolbarSeparator();
        vm.AddToolbarButton("collections_add_20_regular.svg", "Novo", () => _ = NewAsync());
        vm.AddToolbarButton("folder_open_16_regular.svg", "Abrir", () => _ = AskOpenAsync());
        // Diferente do UniGetUI: coleção vazia não tem o que exportar. Vale a coleção inteira, não o filtro da busca.
        EnableWhen(vm.AddToolbarButton(Symbols + "arrow_download_20_regular.svg", "Salvar como",
            () => _ = SaveAsync()), () => _service.Rows.Count > 0);
        EnableWhen(vm.AddToolbarButton("code_20_regular.svg", "Criar script .ps1",
            () => _ = CreateScriptAsync()), () => _service.Rows.Count > 0);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton("dismiss_16_regular.svg", "Remover seleção da coleção",
            () => Remove(CheckedRows())), () => HasCheckedPackages);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "info_20_regular.svg", "Detalhes do pacote",
            () => _ = ShowDetailsForPackage(SelectedItem), showLabel: false), () => HasSelectedItem);
    }

    // ─── Menu de contexto (mesmos itens e ordem do UniGetUI) ────────────────
    protected override ContextMenu? GenerateContextMenu()
    {
        _menuInstall = Item("", "arrow_import_20_regular.svg", () => InstallAsync(Focused()));
        _menuInstall.Header = ShortcutHeader("Instalar", MainActionShortcut);
        _menuOptions = Item("", Symbols + "options_20_regular.svg", () => ShowInstallationOptionsForPackage(SelectedItem));
        _menuOptions.Header = ShortcutHeader("Opções de instalação", OptionsShortcut);
        _menuAsAdmin = Item("Instalar como administrador", Symbols + "shield_20_regular.svg", () => InstallAsync(Focused(), elevated: true));
        _menuInteractive = Item("Instalação interativa", Symbols + "cursor_click_20_regular.svg", () => InstallAsync(Focused(), interactive: true));
        _menuSkipHash = Item("Pular verificação de hash", Symbols + "shield_error_20_regular.svg", () => InstallAsync(Focused(), skipHash: true));
        _menuDownload = Item("Baixar instalador", Symbols + "arrow_download_20_regular.svg", () => DownloadAsync(Focused()));
        var remove = Item("Remover da lista", "dismiss_16_regular.svg", () =>
        {
            Remove(Focused());
            return Task.CompletedTask;
        });
        _menuDetails = Item("", Symbols + "info_20_regular.svg", () => ShowDetailsForPackage(SelectedItem));
        _menuDetails.Header = ShortcutHeader("Detalhes do pacote", DetailsShortcut);

        return new ContextMenu
        {
            Items =
            {
                _menuInstall,
                new Separator(),
                _menuOptions,
                new Separator(),
                _menuAsAdmin,
                _menuInteractive,
                _menuSkipHash,
                _menuDownload,
                new Separator(),
                remove,
                new Separator(),
                _menuDetails,
            },
        };
    }

    protected override void WhenShowingContextMenu(PackageRow package)
    {
        if (_menuInstall is null || _menuOptions is null || _menuAsAdmin is null || _menuInteractive is null
            || _menuSkipHash is null || _menuDownload is null || _menuDetails is null)
            return;

        var valid = IsValid(package);
        _menuInstall.IsEnabled = _menuOptions.IsEnabled = _menuDetails.IsEnabled = valid;
        _menuAsAdmin.IsEnabled = _menuInteractive.IsEnabled = valid && package.Identity.ProviderId is "winget" or "chocolatey";
        _menuSkipHash.IsEnabled = valid && package.Identity.ProviderId == "winget";
        _menuDownload.IsEnabled = CanDownload(package);
    }

    // ─── Ações da base ──────────────────────────────────────────────────────
    protected override void PerformMainPackageAction(PackageRow? package)
    {
        if (package is not null)
            _ = InstallAsync([package]);
    }

    protected override Task ShowDetailsForPackage(PackageRow? package) =>
        package is null || !IsValid(package)
            ? Task.CompletedTask
            : PackageDetailsDialog.ShowAsync(this, package, new PackageDetailsActions(
                PackageDetailsRole.Install,
                ShowInstallOptions: false,
                RunMainAction: _ => InstallAsync([package]),
                LoadDetails: _service.GetDetailsAsync));

    protected override async Task ShowInstallationOptionsForPackage(PackageRow? package)
    {
        if (package is null || !IsValid(package))
            return;

        var options = await InstallOptionsDialog.ShowAsync(this, package, confirmLabel: "Instalar",
            initial: _service.GetOptions(package));
        if (options is null)
            return;

        _service.SetOptions(package, options);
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

        var read = BundlesService.Read(bytes);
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

    private List<PackageRow> CheckedRows() =>
        ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();

    private List<PackageRow> Focused() => SelectedItem is { } package ? [package] : [];

    private static MenuItem Item(string header, string? icon, Func<Task> action)
    {
        var item = new MenuItem { Header = header };
        if (icon is not null)
            item.Icon = LoadMenuIcon(icon);
        item.Click += (_, _) => _ = action();
        return item;
    }
}
