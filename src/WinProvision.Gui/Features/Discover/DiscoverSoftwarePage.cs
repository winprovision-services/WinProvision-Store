// Estrutura inspirada em UniGetUI.Avalonia.Views.SoftwarePages.DiscoverSoftwarePage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32c).
// Sem categorias nem catálogo: a página busca no MultiProviderOrchestrator e instala a seleção.
// Detalhes e opções de instalação abrem em diálogos próprios (BLOCO-34); o painel lateral usa a mesma PackageDetailsView.
// BLOCO-32-FIX: toolbar completa, busca central quando vazia e painel de detalhes, como no UniGetUI.
using WinProvision.Contracts.Packages;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using WinProvision.Gui.Features.Manual;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Gui.Features.Bundles;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Discover;

public sealed class DiscoverSoftwarePage : AbstractPackagesPage, IGlobalSearchTarget
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Symbols/";

    private readonly DiscoverPackagesService _service;

    public DiscoverSoftwarePage(DiscoverPackagesService service) : base(CreateData(service))
    {
        _service = service;
    }

    /// <summary>Disparado depois de cada instalação, para o shell atualizar a barra de operações.</summary>
    public event Action? OperationFinished;

    private static PackagesPageData CreateData(DiscoverPackagesService service) => new()
    {
        PageName = "DiscoverPackages",
        PageTitle = "Descobrir Pacotes",
        IconName = Symbols + "globe_search_24_regular.svg",
        DisableAutomaticPackageLoadOnStart = true,
        DisableFilterOnQueryChange = true,
        MegaQueryBlockEnabled = true,
        StreamRows = service.SearchByPriorityAsync,
        NoPackages_BackgroundText = "Procure por pacotes para começar",
        NoPackages_SubtitleText_Base = "Os resultados de todos os provedores aparecem aqui",
        MainSubtitle_StillLoading = "Pesquisando nos provedores",
        NoMatches_BackgroundText = "Nenhum pacote encontrado para esta busca",
    };

    /// <summary>Envia a consulta da busca global à página e executa a pesquisa.</summary>
    public void SubmitGlobalSearch(string query)
    {
        ViewModel.MegaQueryText = query ?? "";
        ViewModel.SubmitSearch();
    }

    protected override PageRecipe CreateRecipe() => new()
    {
        MainButton = new(Symbols + "arrow_download_20_regular.svg", "Instalar seleção", () => InstallSelectionAsync())
        {
            // Mesmos itens e ordem do UniGetUI.
            Menu =
            [
                new("Instalar como administrador", () => InstallSelectionAsync(o => o with { RunElevated = true })),
                new("Ignorar verificações de integridade", () => InstallSelectionAsync(o => o with { SkipHashCheck = true })),
                new("Instalação interativa", () => InstallSelectionAsync(o => o with { Silent = false })),
                MainMenuItem.Separator,
                new("Baixar instaladores selecionados", () => DownloadInstallersAsync(CheckedRows())),
            ],
        },
        // "Todas as origens" fica antes de "Recarregar" (ordem do UniGetUI).
        LeadingToolbar =
        [
            new(Symbols + "library_20_regular.svg", "Todas as origens") { OpenMenu = ShowSourcesMenu },
            ToolbarItem.Separator,
        ],
        Toolbar =
        [
            ToolbarItem.Separator,
            new(Symbols + "options_20_regular.svg", "Opções de instalação")
                { Run = () => _ = ShowOptionsAsync(SelectedItem), CanExecute = () => HasSelectedItem },
            ToolbarItem.Separator,
            new(Symbols + "window_console_20_regular.svg", "Instalação manual")
                { Run = () => _ = ManualOperations.LaunchAsync(this, SelectedItem, ManualOperationKind.Install), CanExecute = () => HasSelectedItem },
            ToolbarItem.Separator,
            new(Symbols + "info_20_regular.svg", "Detalhes do pacote")
                { Run = () => _ = ShowDetailsAsync(), CanExecute = () => HasSelectedItem, ShowLabel = false },
            ToolbarItem.Separator,
            new("collections_add_20_regular.svg", "Adicionar seleção à coleção")
                { Run = () => AddToBundleRequested?.Invoke(CheckedRows()), CanExecute = () => HasCheckedPackages },
        ],
        // Mesmos itens e ordem do UniGetUI.
        RowMenu =
        [
            new("Instalar", Symbols + "arrow_download_20_regular.svg", () => InstallAsync(Focused())),
            RowMenuItem.Separator,
            new("Opções de instalação", Symbols + "options_20_regular.svg", () => ShowOptionsAsync(SelectedItem)),
            new("Instalação manual", Symbols + "window_console_20_regular.svg",
                () => ManualOperations.LaunchAsync(this, SelectedItem, ManualOperationKind.Install)),
            RowMenuItem.Separator,
            new("Instalar como administrador", Symbols + "shield_20_regular.svg", () => InstallFocusedAsync(o => o with { RunElevated = true })),
            new("Instalação interativa", Symbols + "cursor_click_20_regular.svg", () => InstallFocusedAsync(o => o with { Silent = false })),
            new("Ignorar verificação de hash", Symbols + "shield_error_20_regular.svg", () => InstallFocusedAsync(o => o with { SkipHashCheck = true })),
            new("Baixar instalador", Symbols + "arrow_download_20_regular.svg", () => DownloadInstallersAsync(Focused())),
            RowMenuItem.Separator,
            new("Detalhes do pacote", Symbols + "info_20_regular.svg", ShowDetailsAsync),
            new("Copiar link", Symbols + "share_20_regular.svg")
                { UnavailableReason = "Indisponível: o motor WinProvision ainda não oferece esta opção." },
        ],
        RowAction = package => InstallAsync([package]),
        HasDetailsPane = true,
        Details = DetailsActions,
        Options = ShowOptionsAsync,
    };

    /// <summary>"Adicionar seleção à coleção".</summary>
    public event Action<IReadOnlyList<PackageRow>>? AddToBundleRequested;

    private Task ShowDetailsAsync() => SelectedItem is { } package
        ? PackageDetailsDialog.ShowAsync(this, package, DetailsActions(package))
        : Task.CompletedTask;

    private PackageDetailsActions DetailsActions(PackageRow package) => new(
        PackageDetailsRole.Install,
        ShowInstallOptions: true,
        RunMainAction: options => InstallWithOptionsAsync(package, options),
        LoadDetails: _service.GetDetailsAsync)
    {
        DownloadInstaller = _service.DownloadInstallerAsync,
    };

    private async Task ShowOptionsAsync(PackageRow? package)
    {
        if (package is null)
            return;

        var options = await InstallOptionsDialog.ShowAsync(this, package, confirmLabel: "Instalar");
        if (options is null)
            return;

        await InstallWithOptionsAsync(package, options);
    }

    private async Task InstallWithOptionsAsync(PackageRow package, InstallOptions options)
    {
        try
        {
            await _service.InstallAsync(package, options, CancellationToken.None);
        }
        finally
        {
            OperationFinished?.Invoke();
        }
    }

    /// <summary>Instala as linhas marcadas com as mesmas opções, uma por vez.</summary>
    private async Task InstallPackagesWithOptionsAsync(List<PackageRow> packages, Func<InstallOptions, InstallOptions> change)
    {
        if (packages.Count == 0)
            return;

        try
        {
            foreach (var package in packages)
                await _service.InstallAsync(package, change(InstallOptionsStore.Load(package)), CancellationToken.None);
        }
        finally
        {
            OperationFinished?.Invoke();
        }
    }

    private Task InstallSelectionAsync(Func<InstallOptions, InstallOptions>? change = null)
    {
        var packages = CheckedRows();
        return change is null ? InstallAsync(packages) : InstallPackagesWithOptionsAsync(packages, change);
    }

    private Task InstallFocusedAsync(Func<InstallOptions, InstallOptions> change) =>
        SelectedItem is { } package ? InstallWithOptionsAsync(package, change(InstallOptionsStore.Load(package))) : Task.CompletedTask;

    private Task DownloadInstallersAsync(List<PackageRow> packages) =>
        PackageFileActions.DownloadInstallersAsync(this, packages, _service.DownloadInstallerAsync);

    /// <summary>Menu de origens ("Todas as origens"): marcar ou desmarcar cada gerenciador, como no UniGetUI.</summary>
    private void ShowSourcesMenu(Control anchor)
    {
        var vm = ViewModel;
        var selectAll = new MenuItem { Header = "Selecionar tudo" };
        selectAll.Click += (_, _) => vm.SelectAllSources();
        var clear = new MenuItem { Header = "Limpar seleção" };
        clear.Click += (_, _) => vm.ClearSourceSelection();

        var menu = new MenuFlyout { Items = { selectAll, clear } };
        if (vm.SourceNodes.Count == 0)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem { Header = "Pesquise para listar as origens", IsEnabled = false });
        }
        else
        {
            menu.Items.Add(new Separator());
            foreach (var node in vm.SourceNodes)
            {
                var captured = node;
                var item = new MenuItem
                {
                    Header = node.PackageName,
                    ToggleType = MenuItemToggleType.CheckBox,
                    IsChecked = node.IsSelected,
                };
                item.Click += (_, _) => vm.SetSourceNodeSelected(captured, !captured.IsSelected);
                menu.Items.Add(item);
            }
        }

        menu.ShowAt(anchor);
    }

    private async Task InstallAsync(List<PackageRow> packages)
    {
        if (packages.Count == 0)
            return;

        try
        {
            // O orquestrador já serializa as operações de mutação; o resultado de cada uma fica no histórico da barra.
            await _service.InstallAsync(packages, CancellationToken.None);
        }
        finally
        {
            OperationFinished?.Invoke();
        }
    }
}
