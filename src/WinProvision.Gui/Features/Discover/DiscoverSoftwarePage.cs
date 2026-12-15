// Estrutura inspirada em UniGetUI.Avalonia.Views.SoftwarePages.DiscoverSoftwarePage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32c).
// Sem categorias nem catálogo: a página busca no MultiProviderOrchestrator e instala a seleção.
// Detalhes e opções de instalação abrem em diálogos próprios (BLOCO-34).

using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;

namespace WinProvision.Gui.Features.Discover;

public sealed class DiscoverSoftwarePage : AbstractPackagesPage, IGlobalSearchTarget
{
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
        PageTitle = "Descobrir",
        IconName = "search_20_regular.svg",
        DisableAutomaticPackageLoadOnStart = true,
        DisableFilterOnQueryChange = true,
        LoadRows = (query, cancellationToken) => service.SearchAsync(query, cancellationToken),
        NoPackages_BackgroundText = "Pesquise um pacote na barra superior",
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

    protected override void GenerateToolBar(PackagesPageViewModel vm)
    {
        SetMainButtonState(enabled: true, showDropdown: false);
        SetMainButton("arrow_import_20_regular.svg", "Instalar seleção", () => _ = InstallSelectionAsync());
        EnableMainButtonWhenPackagesChecked();
    }

    protected override void PerformMainPackageAction(PackageRow? package)
    {
        if (package is not null)
            _ = InstallAsync([package]);
    }

    protected override Task ShowDetailsForPackage(PackageRow? package) =>
        package is null ? Task.CompletedTask : PackageDetailsDialog.ShowAsync(this, package);

    protected override async Task ShowInstallationOptionsForPackage(PackageRow? package)
    {
        if (package is null)
            return;

        var options = await InstallOptionsDialog.ShowAsync(this, package, allowVersion: true, confirmLabel: "Instalar");
        if (options is null)
            return;

        try
        {
            await _service.InstallAsync(package, options, CancellationToken.None);
        }
        finally
        {
            OperationFinished?.Invoke();
        }
    }

    private Task InstallSelectionAsync()
    {
        var packages = ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();
        return InstallAsync(packages);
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
