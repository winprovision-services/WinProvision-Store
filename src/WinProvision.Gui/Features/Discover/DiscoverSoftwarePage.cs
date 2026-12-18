// Estrutura inspirada em UniGetUI.Avalonia.Views.SoftwarePages.DiscoverSoftwarePage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32c).
// Sem categorias nem catálogo: a página busca no MultiProviderOrchestrator e instala a seleção.
// Detalhes e opções de instalação abrem em diálogos próprios (BLOCO-34); o painel lateral usa a mesma PackageDetailsView.
// BLOCO-32-FIX: toolbar completa, busca central quando vazia e painel de detalhes, como no UniGetUI.
using WinProvision.Platform.Localization;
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

public sealed class DiscoverSoftwarePage : AbstractPackagesPage
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Icons/Symbols/";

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
        PageTitle = Localizer.T("Discover packages"),
        IconName = Symbols + "globe_search_24_regular.svg",
        DisableAutomaticPackageLoadOnStart = true,
        DisableFilterOnQueryChange = true,
        MegaQueryBlockEnabled = true,
        StreamRows = service.SearchByPriorityAsync,
        NoPackages_BackgroundText = Localizer.T("Search for packages to get started"),
        NoPackages_SubtitleText_Base = Localizer.T("Results from all providers appear here"),
        MainSubtitle_StillLoading = Localizer.T("Searching providers"),
        Loading_ImageName = "caca.png",
        NoMatches_BackgroundText = Localizer.T("No packages found for this search"),
    };

    protected override PageRecipe CreateRecipe() => new()
    {
        MainButton = new(Symbols + "arrow_download_20_regular.svg", Localizer.T("Install selection"), () => InstallSelectionAsync())
        {
            // Mesmos itens e ordem do UniGetUI.
            Menu =
            [
                new(Localizer.T("Install as administrator"), () => InstallSelectionAsync(o => o with { RunElevated = true })),
                new(Localizer.T("Skip integrity checks"), () => InstallSelectionAsync(o => o with { SkipHashCheck = true })),
                new(Localizer.T("Interactive installation"), () => InstallSelectionAsync(o => o with { Silent = false })),
                MainMenuItem.Separator,
                new(Localizer.T("Download selected installers"), () => DownloadInstallersAsync(CheckedRows())),
            ],
        },
        // "Todas as origens" fica antes de "Recarregar" (ordem do UniGetUI).
        LeadingToolbar =
        [
            new(Symbols + "library_20_regular.svg", Localizer.T("All sources")) { OpenMenu = ShowSourcesMenu },
            ToolbarItem.Separator,
        ],
        Toolbar =
        [
            ToolbarItem.Separator,
            new(Symbols + "options_20_regular.svg", Localizer.T("Installation options"))
                { Run = () => _ = ShowOptionsAsync(SelectedItem), CanExecute = () => HasSelectedItem },
            ToolbarItem.Separator,
            new(Symbols + "window_console_20_regular.svg", Localizer.T("Manual installation"))
                { Run = () => _ = ManualOperations.LaunchAsync(this, SelectedItem, ManualOperationKind.Install), CanExecute = () => HasSelectedItem },
            ToolbarItem.Separator,
            new(Symbols + "info_20_regular.svg", Localizer.T("Package details"))
                { Run = () => _ = ShowDetailsAsync(), CanExecute = () => HasSelectedItem, ShowLabel = false },
            ToolbarItem.Separator,
            new("collections_add_20_regular.svg", Localizer.T("Add selection to collection"))
                { Run = () => AddToBundleRequested?.Invoke(CheckedRows()), CanExecute = () => HasCheckedPackages },
        ],
        // Mesmos itens e ordem do UniGetUI.
        RowMenu =
        [
            new(Localizer.T("Install"), Symbols + "arrow_download_20_regular.svg", () => InstallAsync(Focused())),
            RowMenuItem.Separator,
            new(Localizer.T("Installation options"), Symbols + "options_20_regular.svg", () => ShowOptionsAsync(SelectedItem)),
            new(Localizer.T("Manual installation"), Symbols + "window_console_20_regular.svg",
                () => ManualOperations.LaunchAsync(this, SelectedItem, ManualOperationKind.Install)),
            RowMenuItem.Separator,
            new(Localizer.T("Install as administrator"), Symbols + "shield_20_regular.svg", () => InstallFocusedAsync(o => o with { RunElevated = true })),
            new(Localizer.T("Interactive installation"), Symbols + "cursor_click_20_regular.svg", () => InstallFocusedAsync(o => o with { Silent = false })),
            new(Localizer.T("Skip hash check"), Symbols + "shield_error_20_regular.svg", () => InstallFocusedAsync(o => o with { SkipHashCheck = true })),
            new(Localizer.T("Download installer"), Symbols + "arrow_download_20_regular.svg", () => DownloadInstallersAsync(Focused())),
            RowMenuItem.Separator,
            new(Localizer.T("Package details"), Symbols + "info_20_regular.svg", ShowDetailsAsync),
            new(Localizer.T("Copy link"), Symbols + "share_20_regular.svg")
                { UnavailableReason = Localizer.T("Unavailable: the WinProvision engine does not offer this option yet.") },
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

        var choice = await InstallOptionsDialog.ShowAsync(this, package, proceedLabel: Localizer.T("Install"));
        if (choice is { Proceed: true })
            await InstallWithOptionsAsync(package, choice.Options);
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
        var selectAll = new MenuItem { Header = Localizer.T("Select all") };
        selectAll.Click += (_, _) => vm.SelectAllSources();
        var clear = new MenuItem { Header = Localizer.T("Clear selection") };
        clear.Click += (_, _) => vm.ClearSourceSelection();

        var menu = new MenuFlyout { Items = { selectAll, clear } };
        if (vm.SourceNodes.Count == 0)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem { Header = Localizer.T("Search to list the sources"), IsEnabled = false });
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
