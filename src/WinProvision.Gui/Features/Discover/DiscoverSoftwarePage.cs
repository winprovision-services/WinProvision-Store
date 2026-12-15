// Estrutura inspirada em UniGetUI.Avalonia.Views.SoftwarePages.DiscoverSoftwarePage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32c).
// Sem categorias nem catálogo: a página busca no MultiProviderOrchestrator e instala a seleção.
// Detalhes e opções de instalação abrem em diálogos próprios (BLOCO-34); o painel lateral usa a mesma PackageDetailsView.
// BLOCO-32-FIX: toolbar completa, busca central quando vazia e painel de detalhes, como no UniGetUI.
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Gui.Features.Bundles;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;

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

    /// <summary>A página Descobrir tem painel de detalhes lateral (botão no canto inferior direito).</summary>
    protected override bool SupportsDetailsPane => true;

    private static PackagesPageData CreateData(DiscoverPackagesService service) => new()
    {
        PageName = "DiscoverPackages",
        PageTitle = "Descobrir Pacotes",
        IconName = Symbols + "globe_search_24_regular.svg",
        DisableAutomaticPackageLoadOnStart = true,
        DisableFilterOnQueryChange = true,
        MegaQueryBlockEnabled = true,
        LoadRows = (query, cancellationToken) => service.SearchAsync(query, cancellationToken),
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

    protected override void GenerateToolBar(PackagesPageViewModel vm)
    {
        // ── Botão principal: instalar a seleção, com o menu de variantes (▾) como no UniGetUI ──
        SetMainButtonState(enabled: true, showDropdown: true);
        SetMainButton(Symbols + "arrow_download_20_regular.svg", "Instalar seleção", () => _ = InstallSelectionAsync());
        EnableMainButtonWhenPackagesChecked();
        SetMainButtonDropdown(BuildInstallSelectionMenu());

        // ── "Todas as origens" fica antes de "Recarregar" (ordem do UniGetUI) e abre o menu de origens ─
        Button? sourcesButton = null;
        sourcesButton = vm.AddToolbarButton(Symbols + "library_20_regular.svg", "Todas as origens",
            () => ShowSourcesMenu(vm, sourcesButton!));
        if (sourcesButton.Content is StackPanel sourcesContent)
            sourcesContent.Children.Add(new Shared.Controls.SvgIcon { Path = Symbols + "chevron_down_16_regular.svg", Width = 12, Height = 12 });
        var sourcesEntry = vm.ToolbarEntries[^1];
        vm.ToolbarEntries.RemoveAt(vm.ToolbarEntries.Count - 1);
        vm.AddToolbarEntry(sourcesEntry, index: 0);
        vm.AddToolbarSeparator(index: 1);

        // ── Opções de instalação, instalação manual, detalhes e coleção ───────
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "options_20_regular.svg", "Opções de instalação",
            () => _ = ShowInstallationOptionsForPackage(SelectedItem)), () => HasSelectedItem);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "window_console_20_regular.svg", "Instalação manual",
            () => _ = ManualInstallAsync(SelectedItem)), () => HasSelectedItem);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "info_20_regular.svg", "Detalhes do pacote",
            () => _ = ShowDetailsForPackage(SelectedItem), showLabel: false), () => HasSelectedItem);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton("collections_add_20_regular.svg", "Adicionar seleção à coleção",
            () => _ = ExportSelectionToBundleAsync(vm)), () => HasCheckedPackages);
    }

    protected override void PerformMainPackageAction(PackageRow? package)
    {
        if (package is not null)
            _ = InstallAsync([package]);
    }

    protected override Avalonia.Controls.Control? CreateDetailsPaneView(PackageRow package) =>
        new PackageDetailsView(package, DetailsActions(package), embedded: true);

    protected override Task ShowDetailsForPackage(PackageRow? package) =>
        package is null ? Task.CompletedTask : PackageDetailsDialog.ShowAsync(this, package, DetailsActions(package));

    private PackageDetailsActions DetailsActions(PackageRow package) => new(
        PackageDetailsRole.Install,
        ShowInstallOptions: true,
        AllowVersion: true,
        RunMainAction: options => InstallWithOptionsAsync(package, options),
        LoadDetails: _service.GetDetailsAsync)
    {
        DownloadInstaller = _service.DownloadInstallerAsync,
    };

    protected override async Task ShowInstallationOptionsForPackage(PackageRow? package)
    {
        if (package is null)
            return;

        var options = await InstallOptionsDialog.ShowAsync(this, package, allowVersion: true, confirmLabel: "Instalar");
        if (options is null)
            return;

        await InstallWithOptionsAsync(package, options);
    }

    private async Task InstallWithOptionsAsync(PackageRow package, PackageInstallOptions options)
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
    private async Task InstallPackagesWithOptionsAsync(List<PackageRow> packages, PackageInstallOptions options)
    {
        if (packages.Count == 0)
            return;

        try
        {
            foreach (var package in packages)
                await _service.InstallAsync(package, options, CancellationToken.None);
        }
        finally
        {
            OperationFinished?.Invoke();
        }
    }

    private Task InstallSelectionAsync(PackageInstallOptions? options = null)
    {
        var packages = ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();
        return options is null ? InstallAsync(packages) : InstallPackagesWithOptionsAsync(packages, options);
    }

    /// <summary>
    /// Menu ▾ de "Instalar seleção", com os mesmos itens e a mesma ordem do UniGetUI.
    /// </summary>
    private MenuFlyout BuildInstallSelectionMenu()
    {
        var interactive = new MenuItem { Header = "Instalação interativa" };
        interactive.Click += (_, _) => _ = InstallSelectionAsync(new PackageInstallOptions(Silent: false));

        var asAdmin = new MenuItem { Header = "Instalar como administrador" };
        asAdmin.Click += (_, _) => _ = InstallSelectionAsync(new PackageInstallOptions { RunElevated = true });

        var skipHash = new MenuItem { Header = "Ignorar verificações de integridade" };
        skipHash.Click += (_, _) => _ = InstallSelectionAsync(new PackageInstallOptions(CustomArguments: "--ignore-security-hash"));

        var downloadInstallers = new MenuItem { Header = "Baixar instaladores selecionados" };
        downloadInstallers.Click += (_, _) => _ = DownloadInstallersAsync(
            ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList());

        return new MenuFlyout
        {
            Items =
            {
                asAdmin,
                skipHash,
                interactive,
                new Separator(),
                downloadInstallers,
            },
        };
    }

    private async Task DownloadInstallersAsync(List<PackageRow> packages)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (packages.Count == 0 || storage is null)
            return;

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Baixar instalador" });
        var directory = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        if (directory is null)
            return;

        var failures = new List<string>();
        foreach (var package in packages)
        {
            var result = await _service.DownloadInstallerAsync(package.Identity, directory, CancellationToken.None);
            if (!result.IsSuccess)
                failures.Add($"{package.Name}: {result.Message ?? result.ErrorCode.ToString()}");
        }

        if (failures.Count > 0)
            await MessageDialog.ShowAsync(this, "Baixar instalador", string.Join("\n", failures));
    }

    // ─── Menu de contexto (mesmos itens e ordem do UniGetUI) ──────────────
    protected override ContextMenu? GenerateContextMenu()
    {
        MenuItem Item(string header, string icon, Func<Task> action)
        {
            var item = new MenuItem { Header = header, Icon = LoadMenuIcon(Symbols + icon + ".svg") };
            item.Click += (_, _) => _ = action();
            return item;
        }

        Task Install(PackageInstallOptions options) =>
            SelectedItem is { } package ? InstallWithOptionsAsync(package, options) : Task.CompletedTask;

        var copyLink = UnavailableMenuItem("Copiar link");
        copyLink.Icon = LoadMenuIcon(Symbols + "share_20_regular.svg");

        return new ContextMenu
        {
            Items =
            {
                Item("Instalar", "arrow_download_20_regular",
                    () => SelectedItem is { } package ? InstallAsync([package]) : Task.CompletedTask),
                new Separator(),
                Item("Opções de instalação", "options_20_regular", () => ShowInstallationOptionsForPackage(SelectedItem)),
                Item("Instalação manual", "window_console_20_regular", () => ManualInstallAsync(SelectedItem)),
                new Separator(),
                Item("Instalar como administrador", "shield_20_regular",
                    () => Install(new PackageInstallOptions { RunElevated = true })),
                Item("Instalação interativa", "cursor_click_20_regular",
                    () => Install(new PackageInstallOptions(Silent: false))),
                Item("Ignorar verificação de hash", "shield_error_20_regular",
                    () => Install(new PackageInstallOptions(CustomArguments: "--ignore-security-hash"))),
                Item("Baixar instalador", "arrow_download_20_regular",
                    () => SelectedItem is { } package ? DownloadInstallersAsync([package]) : Task.CompletedTask),
                new Separator(),
                Item("Detalhes do pacote", "info_20_regular", () => ShowDetailsForPackage(SelectedItem)),
                copyLink,
            },
        };
    }

    private static MenuItem UnavailableMenuItem(string header)
    {
        var item = new MenuItem { Header = header, IsEnabled = false };
        ToolTip.SetTip(item, "Indisponível: o motor WinProvision ainda não oferece esta opção.");
        ToolTip.SetShowOnDisabled(item, true);
        return item;
    }

    /// <summary>Menu de origens ("Todas as origens"): marcar ou desmarcar cada gerenciador, como no UniGetUI.</summary>
    private static void ShowSourcesMenu(PackagesPageViewModel vm, Button anchor)
    {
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

    /// <summary>Copia o comando de instalação manual do provedor e mostra as instruções.</summary>
    private async Task ManualInstallAsync(PackageRow? package)
    {
        if (package is null)
            return;

        var command = ManualInstallCommand(package);
        if (command is null)
        {
            await MessageDialog.ShowAsync(this, "Instalação manual",
                "Este provedor não oferece instalação manual por comando.");
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(command);
            await MessageDialog.ShowAsync(this, "Instalação manual",
                $"O comando foi copiado. Execute-o no terminal:\n\n{command}");
            return;
        }

        await MessageDialog.ShowAsync(this, "Instalação manual", $"Execute no terminal:\n\n{command}");
    }

    private static string? ManualInstallCommand(PackageRow package) => package.Identity.ProviderId switch
    {
        "winget" => $"winget install --id {package.Id} --exact",
        "msstore" => $"winget install --id {package.Id} --exact --source msstore",
        "choco" => $"choco install {package.Id}",
        _ => null,
    };

    /// <summary>Salva os pacotes marcados como uma coleção (.ubundle ou .json do winget), como na página Coleções.</summary>
    private async Task ExportSelectionToBundleAsync(PackagesPageViewModel vm)
    {
        var rows = vm.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (rows.Count == 0 || storage is null)
            return;

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Adicionar à coleção",
            SuggestedFileName = "colecao.ubundle",
            DefaultExtension = "ubundle",
            FileTypeChoices =
            [
                new FilePickerFileType("Coleção WinProvision/UniGetUI") { Patterns = ["*.ubundle"] },
                new FilePickerFileType("JSON do winget") { Patterns = ["*.json"] },
            ],
        });
        if (file is null)
            return;

        var format = file.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? BundleFormat.Winget
            : BundleFormat.UniGetUI;
        var (bytes, skipped) = BundlesService.Serialize(rows, format);

        try
        {
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(bytes);
        }
        catch (IOException ex)
        {
            await MessageDialog.ShowAsync(this, "Adicionar à coleção", $"Não foi possível salvar a coleção: {ex.Message}");
            return;
        }

        if (skipped > 0)
            await MessageDialog.ShowAsync(this, "Adicionar à coleção",
                $"{skipped} pacote(s) não puderam ser incluídos no formato escolhido.");
    }
}
