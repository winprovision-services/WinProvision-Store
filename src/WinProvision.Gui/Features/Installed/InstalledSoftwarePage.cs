// Porte adaptado de UniGetUI.Avalonia.Views.SoftwarePages.InstalledPackagesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Mesma barra de ferramentas, menu de botão e menu de contexto, ligados ao motor do WinProvision Store.
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;
using IgnoredUpdatesStore = WinProvision.Core.Storage.IgnoredUpdatesStore;

namespace WinProvision.Gui.Features.Installed;

public sealed class InstalledSoftwarePage : AbstractPackagesPage
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Symbols/";
    private const string Title = "Pacotes Instalados";

    private readonly InstalledPackagesService _service;
    private readonly UpdatesPackagesService _updates;

    // Itens do menu de contexto cujo estado depende do pacote focado. O menu é criado no construtor da base.
    private MenuItem? _menuOptions;
    private MenuItem? _menuManual;
    private MenuItem? _menuOpenLocation;
    private MenuItem? _menuAsAdmin;
    private MenuItem? _menuInteractive;
    private MenuItem? _menuRemoveData;
    private MenuItem? _menuUpdate;
    private MenuItem? _menuUpdateAsAdmin;
    private MenuItem? _menuDownload;
    private MenuItem? _menuReinstall;
    private MenuItem? _menuUninstallThenReinstall;
    private MenuItem? _menuIgnoreUpdates;
    private MenuItem? _menuDetails;
    private MenuItem? _menuCopyLink;
    private PackageRow? _menuPackage;
    private string? _copyLink;

    public InstalledSoftwarePage(InstalledPackagesService service, UpdatesPackagesService updates) : base(CreateData(service))
    {
        _service = service;
        _updates = updates;
    }

    /// <summary>Disparado depois de cada operação, para a barra de operações.</summary>
    public event Action? OperationFinished;

    /// <summary>A lista de atualizações mudou (atualizou, ignorou ou desinstalou).</summary>
    public event Action? UpdatesChanged;

    /// <summary>"Adicionar seleção à coleção".</summary>
    public event Action<IReadOnlyList<PackageRow>>? AddToBundleRequested;

    private static PackagesPageData CreateData(InstalledPackagesService service) => new()
    {
        PageName = "InstalledPackages",
        PageTitle = Title,
        IconName = "apps_20_regular.svg",
        DisableSuggestedResultsRadio = true,
        PackagesAreCheckedByDefault = false,
        ShowLastLoadTime = true,
        LoadRows = (_, cancellationToken) => service.LoadAsync(cancellationToken),
        NoPackages_BackgroundText = "Nenhum pacote foi encontrado",
        NoPackages_SubtitleText_Base = "Nenhum pacote foi encontrado",
        MainSubtitle_StillLoading = "Carregando pacotes",
        NoMatches_BackgroundText = "Nenhum resultado corresponde aos critérios",
    };

    protected override void GenerateToolBar(PackagesPageViewModel vm)
    {
        // ── Botão principal e variantes de desinstalação ────────────────────
        SetMainButtonState(enabled: true, showDropdown: true);
        SetMainButton("dismiss_16_regular.svg", "Desinstalar seleção", () => _ = UninstallAsync(CheckedRows()));
        EnableMainButtonWhenPackagesChecked();
        SetMainButtonDropdown(new MenuFlyout
        {
            Items =
            {
                Item("Desinstalar como administrador", null, () => UninstallAsync(CheckedRows(), AsAdmin)),
                Item("Desinstalação interativa", null, () => UninstallAsync(CheckedRows(), Interactive)),
                new Separator(),
                Item("Baixar instaladores selecionados", null,
                    () => DownloadAsync(CheckedRows().Where(CanDownload).ToList())),
            },
        });

        // ── Botões da barra ────────────────────────────────────────────────
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "options_20_regular.svg", "Opções de desinstalação",
            () => _ = ShowInstallationOptionsForPackage(SelectedItem), showLabel: false),
            () => SelectedItem is { } package && !IsLocal(package));
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "window_console_20_regular.svg", "Desinstalação manual",
            () => _ = ManualUninstallAsync(SelectedItem)), () => SelectedItem is { } package && !IsLocal(package));
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "info_20_regular.svg", "Detalhes do pacote",
            () => _ = ShowDetailsForPackage(SelectedItem), showLabel: false), () => HasSelectedItem);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton("prohibited_20_regular.svg", "Ignorar pacotes selecionados",
            () => _ = IgnoreSelectionAsync()), () => HasCheckedPackages);
        vm.AddToolbarButton("list_20_regular.svg", "Gerenciar atualizações ignoradas", () => _ = ManageIgnoredAsync());
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton("collections_add_20_regular.svg", "Adicionar seleção à coleção",
            () => AddToBundleRequested?.Invoke(CheckedRows())), () => HasCheckedPackages);
        vm.AddToolbarButton("document_20_regular.svg", "Exportar para CSV", () => _ = PackageFileActions.ExportCsvAsync(
            this, ViewModel.FilteredPackages.Select(wrapper => wrapper.Package).ToList(), "pacotes-instalados.csv"));
    }

    // ─── Menu de contexto (mesmos itens e ordem do UniGetUI) ────────────────
    protected override ContextMenu? GenerateContextMenu()
    {
        var uninstall = Item("", "dismiss_16_regular.svg", () => UninstallAsync(Focused()));
        uninstall.Header = ShortcutHeader("Desinstalar", MainActionShortcut);
        _menuOptions = Item("", Symbols + "options_20_regular.svg", () => ShowInstallationOptionsForPackage(SelectedItem));
        _menuOptions.Header = ShortcutHeader("Opções de desinstalação", OptionsShortcut);
        _menuManual = Item("Desinstalação manual", Symbols + "window_console_20_regular.svg", () => ManualUninstallAsync(SelectedItem));
        _menuOpenLocation = Item("Abrir local de instalação", "folder_open_16_regular.svg", () => OpenInstallLocationAsync(SelectedItem));
        _menuAsAdmin = Item("Desinstalar como administrador", Symbols + "shield_20_regular.svg", () => UninstallAsync(Focused(), AsAdmin));
        _menuInteractive = Item("Desinstalação interativa", Symbols + "cursor_click_20_regular.svg", () => UninstallAsync(Focused(), Interactive));
        _menuRemoveData = Item("Desinstalar e remover os dados", "dismiss_16_regular.svg",
            () => UninstallAsync(Focused(), options => options with { RemoveData = true }));
        _menuUpdate = Item("Atualizar", "arrow_sync_20_regular.svg", () => UpdateAsync(SelectedItem, elevated: false));
        _menuUpdateAsAdmin = Item("Atualizar como administrador", Symbols + "shield_20_regular.svg", () => UpdateAsync(SelectedItem, elevated: true));
        _menuDownload = Item("Baixar instalador", Symbols + "arrow_download_20_regular.svg", () => DownloadAsync(Focused()));
        _menuReinstall = Item("Reinstalar pacote", "arrow_repeat_all_16_regular.svg", () => ReinstallAsync(SelectedItem));
        _menuUninstallThenReinstall = Item("Desinstalar o pacote e depois reinstalar", "arrow_undo_16_regular.svg",
            () => UninstallThenReinstallAsync(SelectedItem));
        _menuIgnoreUpdates = Item("Ignorar atualizações deste pacote", "prohibited_20_regular.svg", () => ToggleIgnoreAsync(SelectedItem));
        _menuDetails = Item("", Symbols + "info_20_regular.svg", () => ShowDetailsForPackage(SelectedItem));
        _menuDetails.Header = ShortcutHeader("Detalhes do pacote", DetailsShortcut);
        _menuCopyLink = Item("Copiar link", "link_20_regular.svg", CopyLinkAsync);

        return new ContextMenu
        {
            Items =
            {
                uninstall,
                new Separator(),
                _menuOptions,
                _menuManual,
                _menuOpenLocation,
                new Separator(),
                _menuAsAdmin,
                _menuInteractive,
                _menuRemoveData,
                new Separator(),
                _menuUpdate,
                _menuUpdateAsAdmin,
                new Separator(),
                _menuDownload,
                new Separator(),
                _menuReinstall,
                _menuUninstallThenReinstall,
                new Separator(),
                _menuIgnoreUpdates,
                new Separator(),
                _menuDetails,
                _menuCopyLink,
            },
        };
    }

    protected override void WhenShowingContextMenu(PackageRow package)
    {
        if (_menuOptions is null || _menuManual is null || _menuOpenLocation is null || _menuAsAdmin is null
            || _menuInteractive is null || _menuRemoveData is null || _menuUpdate is null || _menuUpdateAsAdmin is null
            || _menuDownload is null || _menuReinstall is null || _menuUninstallThenReinstall is null
            || _menuIgnoreUpdates is null || _menuDetails is null || _menuCopyLink is null)
            return;

        // Programas sem fonte (só no registro do Windows) não podem ser baixados nem reinstalados.
        var remote = !IsLocal(package);
        _menuOptions.IsEnabled = _menuManual.IsEnabled = _menuReinstall.IsEnabled =
            _menuUninstallThenReinstall.IsEnabled = _menuDetails.IsEnabled = _menuIgnoreUpdates.IsEnabled = remote;
        _menuAsAdmin.IsEnabled = _menuInteractive.IsEnabled = SupportsAdmin(package);
        _menuRemoveData.IsEnabled = package.Identity.ProviderId == "winget";
        _menuDownload.IsEnabled = CanDownload(package);

        var upgrade = Upgradable(package);
        _menuUpdate.IsEnabled = upgrade is not null;
        _menuUpdate.Header = upgrade is null ? "Atualizar" : $"Atualizar para a versão {upgrade.NewVersion}";
        _menuUpdateAsAdmin.IsEnabled = upgrade is not null && SupportsAdmin(package);

        _menuIgnoreUpdates.Header = IsIgnored(package)
            ? "Não ignorar mais as atualizações deste pacote"
            : "Ignorar atualizações deste pacote";

        _menuPackage = package;
        _copyLink = null;
        _menuCopyLink.IsEnabled = false;
        _menuOpenLocation.IsEnabled = false;
        _ = UpdateInstallLocationAsync(package);
        if (remote)
            _ = UpdateCopyLinkAsync(package);
    }

    private async Task UpdateInstallLocationAsync(PackageRow package)
    {
        var location = await _service.GetInstallLocationAsync(package);
        if (_menuOpenLocation is not null && ReferenceEquals(_menuPackage, package))
            _menuOpenLocation.IsEnabled = location is not null;
    }

    // O link copiado é a página oficial do pacote informada pelo gerenciador.
    private async Task UpdateCopyLinkAsync(PackageRow package)
    {
        var details = await _service.GetDetailsAsync(package.Identity, CancellationToken.None);
        if (_menuCopyLink is null || !ReferenceEquals(_menuPackage, package))
            return;

        _copyLink = Uri.TryCreate(details.Value?.Homepage, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
                ? url.AbsoluteUri
                : null;
        _menuCopyLink.IsEnabled = _copyLink is not null;
    }

    private async Task CopyLinkAsync()
    {
        if (_copyLink is { } link && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(link);
    }

    private async Task OpenInstallLocationAsync(PackageRow? package)
    {
        if (package is not null && await _service.GetInstallLocationAsync(package) is { } folder && Directory.Exists(folder))
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }

    // ─── Ações da base ──────────────────────────────────────────────────────
    protected override void PerformMainPackageAction(PackageRow? package)
    {
        if (package is not null)
            _ = UninstallAsync([package]);
    }

    protected override bool SupportsDetailsPane => true;

    protected override Control? CreateDetailsPaneView(PackageRow package) =>
        new PackageDetailsView(package, DetailsActions(package), embedded: true);

    protected override Task ShowDetailsForPackage(PackageRow? package) =>
        package is null ? Task.CompletedTask : PackageDetailsDialog.ShowAsync(this, package, DetailsActions(package));

    private PackageDetailsActions DetailsActions(PackageRow package) => new(
        PackageDetailsRole.Uninstall,
        ShowInstallOptions: false,
        AllowVersion: false,
        RunMainAction: async options =>
            await FinishAsync("desinstalação(ões)", await _service.UninstallAsync(package, options, CancellationToken.None)),
        LoadDetails: _service.GetDetailsAsync)
    {
        DownloadInstaller = _service.DownloadInstallerAsync,
        Confirm = anchor => ConfirmUninstallAsync([package], anchor),
    };

    protected override async Task ShowInstallationOptionsForPackage(PackageRow? package)
    {
        if (package is null || IsLocal(package))
            return;

        var options = await InstallOptionsDialog.ShowAsync(this, package, allowVersion: false, confirmLabel: "Desinstalar");
        if (options is not null && await ConfirmUninstallAsync([package]))
            await FinishAsync("desinstalação(ões)", await _service.UninstallAsync(package, options, CancellationToken.None));
    }

    // ─── Ações da página ────────────────────────────────────────────────────
    private static PackageInstallOptions AsAdmin(PackageInstallOptions options) => options with { RunElevated = true };

    private static PackageInstallOptions Interactive(PackageInstallOptions options) => options with { Silent = false };

    private static bool IsLocal(PackageRow row) => row.Identity.ProviderId == "winget" && row.Identity.Source is null;

    private static bool SupportsAdmin(PackageRow row) => row.Identity.ProviderId is "winget" or "choco";

    private static bool CanDownload(PackageRow row) => row.Identity.ProviderId == "winget" && !IsLocal(row);

    private PackageRow? Upgradable(PackageRow row) =>
        _updates.LastLoaded.FirstOrDefault(item => item.RowKey == row.RowKey);

    private bool IsIgnored(PackageRow row) =>
        _updates.Ignored.Entries.Any(entry => entry.Key == row.RowKey);

    private List<PackageRow> CheckedRows() =>
        ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();

    private List<PackageRow> Focused() => SelectedItem is { } package ? [package] : [];

    private Task DownloadAsync(List<PackageRow> rows) =>
        PackageFileActions.DownloadInstallersAsync(this, rows, _service.DownloadInstallerAsync);

    // Desinstalar não tem volta: todo caminho (botão, menu, Ctrl+Enter) confirma antes.
    private async Task UninstallAsync(List<PackageRow> rows, Func<PackageInstallOptions, PackageInstallOptions>? adjust = null)
    {
        if (rows.Count == 0 || !await ConfirmUninstallAsync(rows))
            return;

        await FinishAsync("desinstalação(ões)", await _service.UninstallAsync(rows, CancellationToken.None, adjust));
    }

    private Task<bool> ConfirmUninstallAsync(List<PackageRow> rows, Control? anchor = null) => MessageDialog.ShowAsync(
        anchor ?? this,
        "Tem certeza?",
        rows.Count == 1
            ? $"Deseja mesmo desinstalar {rows[0].Name}?"
            : $"Deseja mesmo desinstalar os {rows.Count} pacotes a seguir?\n"
                + string.Join('\n', rows.Take(10).Select(row => "- " + row.Name))
                + (rows.Count > 10 ? $"\n… e mais {rows.Count - 10}" : ""),
        "Desinstalar");

    private async Task ReinstallAsync(PackageRow? package)
    {
        if (package is not null && !IsLocal(package))
            await FinishAsync("reinstalação(ões)", await _service.ReinstallAsync(package, CancellationToken.None));
    }

    private async Task UninstallThenReinstallAsync(PackageRow? package)
    {
        if (package is null || IsLocal(package) || !await ConfirmUninstallAsync([package]))
            return;

        await FinishAsync("operação(ões)", await _service.UninstallThenReinstallAsync(package, CancellationToken.None));
    }

    private async Task UpdateAsync(PackageRow? package, bool elevated)
    {
        if (package is null || Upgradable(package) is not { } upgrade)
            return;

        package.State = PackageRowState.Processing;
        try
        {
            await FinishAsync("atualização(ões)", await _updates.UpgradeAsync(
                [upgrade], CancellationToken.None, (_, options) => options with { RunElevated = elevated }));
        }
        finally
        {
            package.State = PackageRowState.Idle;
        }
    }

    private async Task FinishAsync(string what, IReadOnlyList<PackageOperationOutcome> outcomes)
    {
        if (outcomes.Count == 0)
            return;

        OperationFinished?.Invoke();
        UpdatesChanged?.Invoke();
        ViewModel.TriggerReload();

        var failed = outcomes.Where(outcome => !outcome.Result.IsSuccess).ToList();
        if (failed.Count == 0)
            return;

        var lines = failed.Take(5).Select(outcome =>
            $"- {outcome.Package.Name}: {outcome.Result.Message ?? outcome.Result.ErrorCode.ToString()}");
        await MessageDialog.ShowAsync(this, Title,
            $"{failed.Count} de {outcomes.Count} {what} falharam:\n{string.Join('\n', lines)}");
    }

    private async Task IgnoreSelectionAsync()
    {
        var rows = CheckedRows().Where(row => !IsLocal(row)).ToList();
        if (rows.Count == 0 || !await MessageDialog.ShowAsync(this, "Ignorar atualizações",
                $"Ignorar todas as atualizações futuras de {rows.Count} pacote(s)?", "Ignorar"))
            return;

        await ChangeRulesAsync(store => store.Ignore(rows));
    }

    private Task ToggleIgnoreAsync(PackageRow? package)
    {
        if (package is null || IsLocal(package))
            return Task.CompletedTask;

        return ChangeRulesAsync(store =>
        {
            if (IsIgnored(package))
                store.Remove(package.RowKey);
            else
                store.Ignore([package]);
        });
    }

    private async Task ChangeRulesAsync(Action<IgnoredUpdatesStore> change)
    {
        try
        {
            change(_updates.Ignored);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await MessageDialog.ShowAsync(this, "Ignorar atualizações",
                $"Não foi possível salvar a lista de atualizações ignoradas: {e.Message}");
            return;
        }

        UpdatesChanged?.Invoke();
    }

    private async Task ManageIgnoredAsync()
    {
        if (await ManageIgnoredUpdatesDialog.ShowAsync(this, _updates.Ignored))
            UpdatesChanged?.Invoke();
    }

    /// <summary>Copia o comando de desinstalação do provedor e mostra as instruções.</summary>
    private async Task ManualUninstallAsync(PackageRow? package)
    {
        if (package is null || IsLocal(package))
            return;

        var command = package.Identity.ProviderId switch
        {
            "winget" => $"winget uninstall --id {package.Id} --exact",
            "msstore" => $"winget uninstall --id {package.Id} --exact --source msstore",
            "choco" => $"choco uninstall {package.Id}",
            _ => null,
        };
        if (command is null)
        {
            await MessageDialog.ShowAsync(this, "Desinstalação manual", "Este provedor não oferece desinstalação manual por comando.");
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
            await clipboard.SetTextAsync(command);
        await MessageDialog.ShowAsync(this, "Desinstalação manual",
            (clipboard is null ? "Execute no terminal:" : "O comando foi copiado. Execute-o no terminal:") + $"\n\n{command}");
    }

    private static MenuItem Item(string header, string? icon, Func<Task> action)
    {
        var item = new MenuItem { Header = header, Icon = icon is null ? null : LoadMenuIcon(icon) };
        item.Click += (_, _) => _ = action();
        return item;
    }
}
