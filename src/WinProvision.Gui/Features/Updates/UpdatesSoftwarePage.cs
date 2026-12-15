// Porte adaptado de UniGetUI.Avalonia.Views.SoftwarePages.SoftwareUpdatesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Mesma barra de ferramentas, menu de botão e menu de contexto, ligados ao motor do WinProvision Store.
using WinProvision.Core.Storage;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;

namespace WinProvision.Gui.Features.Updates;

public sealed class UpdatesSoftwarePage : AbstractPackagesPage
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Symbols/";
    private const string Title = "Atualizações de Software";

    private readonly UpdatesPackagesService _service;

    // Item do menu de contexto cujo estado depende do pacote focado. O menu é criado no construtor da base.
    private MenuItem? _menuReleaseNotes;
    private MenuItem? _menuAsAdmin;
    private MenuItem? _menuInteractive;
    private MenuItem? _menuSkipHash;
    private MenuItem? _menuDownload;
    private MenuItem? _menuOpenLocation;
    private PackageRow? _releaseNotesPackage;

    public UpdatesSoftwarePage(UpdatesPackagesService service) : base(CreateData(service))
    {
        _service = service;
        service.CountChanged += count => UpdatesCountChanged?.Invoke(count);
        service.Loaded += rows => PackagesLoaded?.Invoke(rows);
    }

    /// <summary>Número de atualizações carregadas (sem as ignoradas), para o badge da barra lateral.</summary>
    public event Action<int>? UpdatesCountChanged;

    /// <summary>Disparado a cada verificação concluída, para a instalação automática e a notificação.</summary>
    public event Action<IReadOnlyList<PackageRow>>? PackagesLoaded;

    /// <summary>Disparado depois de cada atualização, para a barra de operações.</summary>
    public event Action? OperationFinished;

    private static PackagesPageData CreateData(UpdatesPackagesService service) => new()
    {
        PageName = "UpdatesPackages",
        PageTitle = Title,
        IconName = Symbols + "arrow_sync_24_regular.svg",
        RoleIsUpdateLike = true,
        DisableSuggestedResultsRadio = true,
        PackagesAreCheckedByDefault = true,
        ShowLastLoadTime = true,
        LoadRows = (_, cancellationToken) => service.LoadAsync(cancellationToken),
        NoPackages_IconPath = "checkmark_circle_20_regular.svg",
        NoPackages_BackgroundText = "Oba! Nenhuma atualização foi encontrada.",
        NoPackages_SubtitleText_Base = "Está tudo atualizado",
        MainSubtitle_StillLoading = "Carregando pacotes",
        NoMatches_BackgroundText = "Nenhum resultado corresponde aos critérios",
    };

    /// <summary>Instalação automática: atualiza as linhas informadas e recarrega a lista.</summary>
    public Task UpdatePackagesAsync(List<PackageRow> rows) => RunUpgradeAsync(rows);

    protected override void GenerateToolBar(PackagesPageViewModel vm)
    {
        // ── Botão principal e variantes de atualização ──────────────────────
        SetMainButtonState(enabled: true, showDropdown: true);
        SetMainButton(Symbols + "arrow_sync_20_regular.svg", "Atualizar seleção", () => _ = RunUpgradeAsync(CheckedRows()));
        EnableMainButtonWhenPackagesChecked();
        SetMainButtonDropdown(new MenuFlyout
        {
            Items =
            {
                Item("Atualizar como administrador", null, () => RunUpgradeAsync(CheckedRows(), AsAdmin)),
                Item("Ignorar verificações de integridade", null, () => RunUpgradeAsync(CheckedRows(), SkipHash)),
                Item("Atualização interativa", null, () => RunUpgradeAsync(CheckedRows(), Interactive)),
                new Separator(),
                Item("Baixar instaladores selecionados", null, () => DownloadAsync(CheckedRows())),
                new Separator(),
                Item("Desinstalar pacotes selecionados", null, () => UninstallAsync(CheckedRows())),
            },
        });

        // ── Botões da barra ────────────────────────────────────────────────
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "options_20_regular.svg", "Opções de atualização",
            () => _ = ShowInstallationOptionsForPackage(SelectedItem), showLabel: false), () => HasSelectedItem);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "window_console_20_regular.svg", "Atualização manual",
            () => _ = ManualUpdateAsync(SelectedItem)), () => HasSelectedItem);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton(Symbols + "info_20_regular.svg", "Detalhes do pacote",
            () => _ = ShowDetailsForPackage(SelectedItem), showLabel: false), () => HasSelectedItem);
        vm.AddToolbarSeparator();
        EnableWhen(vm.AddToolbarButton("prohibited_20_regular.svg", "Ignorar pacotes selecionados",
            () => _ = IgnoreSelectionAsync()), () => HasCheckedPackages);
        vm.AddToolbarButton("list_20_regular.svg", "Gerenciar atualizações ignoradas", () => _ = ManageIgnoredAsync());
        vm.AddToolbarSeparator();
        vm.AddToolbarButton("document_20_regular.svg", "Exportar para CSV", () => _ = PackageFileActions.ExportCsvAsync(
            this, ViewModel.FilteredPackages.Select(wrapper => wrapper.Package).ToList(), "atualizacoes.csv"));
    }

    // ─── Menu de contexto (mesmos itens e ordem do UniGetUI) ────────────────
    protected override ContextMenu? GenerateContextMenu()
    {
        _menuReleaseNotes = Item("Notas da versão", "info_20_regular.svg", () => ShowReleaseNotesAsync(SelectedItem));

        _menuOpenLocation = Item("Abrir local de instalação", "folder_open_16_regular.svg", () => OpenInstallLocationAsync(SelectedItem));
        _menuAsAdmin = Item("Atualizar como administrador", Symbols + "shield_20_regular.svg", () => RunUpgradeAsync(Focused(), AsAdmin));
        _menuInteractive = Item("Atualização interativa", Symbols + "cursor_click_20_regular.svg", () => RunUpgradeAsync(Focused(), Interactive));
        _menuSkipHash = Item("Ignorar verificação de hash", Symbols + "shield_error_20_regular.svg", () => RunUpgradeAsync(Focused(), SkipHash));
        _menuDownload = Item("Baixar instalador", Symbols + "arrow_download_20_regular.svg", () => DownloadAsync(Focused()));

        var pause = new MenuItem { Header = "Pausar atualizações por", Icon = LoadMenuIcon("clock_20_regular.svg") };
        foreach (var (label, days) in new[]
        {
            ("1 dia", 1), ("3 dias", 3), ("1 semana", 7), ("2 semanas", 14),
            ("4 semanas", 28), ("3 meses", 84), ("6 meses", 168), ("1 ano", 336),
        })
            pause.Items.Add(Item(label, null, () => ChangeRulesAsync(store =>
            {
                if (SelectedItem is { } package)
                    store.Pause(package, days);
            })));

        var update = Item("", "arrow_sync_20_regular.svg", () => RunUpgradeAsync(Focused()));
        update.Header = ShortcutHeader("Atualizar", MainActionShortcut);
        var options = Item("", Symbols + "options_20_regular.svg", () => ShowInstallationOptionsForPackage(SelectedItem));
        options.Header = ShortcutHeader("Opções de atualização", OptionsShortcut);
        var details = Item("", Symbols + "info_20_regular.svg", () => ShowDetailsForPackage(SelectedItem));
        details.Header = ShortcutHeader("Detalhes do pacote", DetailsShortcut);

        return new ContextMenu
        {
            Items =
            {
                update,
                new Separator(),
                options,
                Item("Atualização manual", Symbols + "window_console_20_regular.svg", () => ManualUpdateAsync(SelectedItem)),
                _menuOpenLocation,
                new Separator(),
                _menuAsAdmin,
                _menuInteractive,
                _menuSkipHash,
                _menuDownload,
                new Separator(),
                Item("Desinstalar o pacote e depois atualizar", "arrow_undo_16_regular.svg", () => UninstallThenUpdateAsync(SelectedItem)),
                Item("Desinstalar pacote", "dismiss_16_regular.svg", () => UninstallAsync(Focused())),
                new Separator(),
                Item("Ignorar atualizações deste pacote", "prohibited_20_regular.svg", () => ChangeRulesAsync(store => store.Ignore(Focused()))),
                Item("Pular esta versão", "eye_off_20_regular.svg", () => ChangeRulesAsync(store =>
                {
                    if (SelectedItem is { } package)
                        store.SkipVersion(package);
                })),
                pause,
                new Separator(),
                _menuReleaseNotes,
                details,
            },
        };
    }

    protected override void WhenShowingContextMenu(PackageRow package)
    {
        if (_menuReleaseNotes is null || _menuAsAdmin is null || _menuInteractive is null
            || _menuSkipHash is null || _menuDownload is null || _menuOpenLocation is null)
            return;

        // O que cada gerenciador suporta: a Microsoft Store não tem elevação, modo interativo nem hash; só o WinGet baixa.
        var provider = package.Identity.ProviderId;
        _menuAsAdmin.IsEnabled = _menuInteractive.IsEnabled = _menuSkipHash.IsEnabled = provider is "winget" or "choco";
        _menuDownload.IsEnabled = provider == "winget";
        _menuOpenLocation.IsEnabled = false;
        _ = UpdateInstallLocationAvailabilityAsync(package);

        _releaseNotesPackage = package;
        _menuReleaseNotes.IsEnabled = false;
        _ = UpdateReleaseNotesAvailabilityAsync(package);
    }

    private async Task UpdateInstallLocationAvailabilityAsync(PackageRow package)
    {
        var location = await _service.GetInstallLocationAsync(package);
        if (_menuOpenLocation is not null && ReferenceEquals(_releaseNotesPackage, package))
            _menuOpenLocation.IsEnabled = location is not null;
    }

    private async Task OpenInstallLocationAsync(PackageRow? package)
    {
        if (package is not null && await _service.GetInstallLocationAsync(package) is { } folder && Directory.Exists(folder))
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }

    private async Task UpdateReleaseNotesAvailabilityAsync(PackageRow package)
    {
        var details = await _service.GetDetailsAsync(package.Identity, CancellationToken.None);
        if (_menuReleaseNotes is not null && ReferenceEquals(_releaseNotesPackage, package))
            _menuReleaseNotes.IsEnabled = details.Value is { } value
                && (ReleaseNotesUrl(value.ReleaseNotesUrl) is not null || !string.IsNullOrWhiteSpace(value.ReleaseNotes));
    }

    private static Uri? ReleaseNotesUrl(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
            ? url
            : null;

    private async Task ShowReleaseNotesAsync(PackageRow? package)
    {
        if (package is null)
            return;

        var details = await _service.GetDetailsAsync(package.Identity, CancellationToken.None);
        if (ReleaseNotesUrl(details.Value?.ReleaseNotesUrl) is { } url)
            Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
        else
            await ShowDetailsForPackage(package);
    }

    // ─── Ações da base ──────────────────────────────────────────────────────
    protected override void PerformMainPackageAction(PackageRow? package)
    {
        if (package is not null)
            _ = RunUpgradeAsync([package]);
    }

    protected override bool SupportsDetailsPane => true;

    protected override Avalonia.Controls.Control? CreateDetailsPaneView(PackageRow package) =>
        new PackageDetailsView(package, DetailsActions(package), embedded: true);

    protected override Task ShowDetailsForPackage(PackageRow? package) =>
        package is null ? Task.CompletedTask : PackageDetailsDialog.ShowAsync(this, package, DetailsActions(package));

    private PackageDetailsActions DetailsActions(PackageRow package) => new(
        PackageDetailsRole.Update,
        ShowInstallOptions: true,
        AllowVersion: false,
        RunMainAction: options => UpgradeWithOptionsAsync(package, options),
        LoadDetails: _service.GetDetailsAsync)
    {
        DownloadInstaller = _service.DownloadInstallerAsync,
    };

    protected override async Task ShowInstallationOptionsForPackage(PackageRow? package)
    {
        if (package is null)
            return;

        var options = await InstallOptionsDialog.ShowAsync(this, package, allowVersion: false, confirmLabel: "Atualizar");
        if (options is not null)
            await UpgradeWithOptionsAsync(package, options);
    }

    // ─── Ações da página ────────────────────────────────────────────────────
    private static PackageInstallOptions AsAdmin(PackageRow row, PackageInstallOptions options) =>
        options with { RunElevated = true };

    private static PackageInstallOptions Interactive(PackageRow row, PackageInstallOptions options) =>
        options with { Silent = false };

    // Cada gerenciador tem o próprio argumento para pular a verificação; a Microsoft Store não tem.
    private static PackageInstallOptions SkipHash(PackageRow row, PackageInstallOptions options)
    {
        var argument = row.Identity.ProviderId switch
        {
            "winget" => "--ignore-security-hash",
            "choco" => "--ignore-checksums",
            _ => null,
        };
        return argument is null ? options : options with { CustomArguments = $"{options.CustomArguments} {argument}".Trim() };
    }

    private static MenuItem Item(string header, string? icon, Func<Task> action)
    {
        var item = new MenuItem { Header = header, Icon = icon is null ? null : LoadMenuIcon(icon) };
        item.Click += (_, _) => _ = action();
        return item;
    }

    private List<PackageRow> CheckedRows() =>
        ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();

    private List<PackageRow> Focused() => SelectedItem is { } package ? [package] : [];

    private Task DownloadAsync(List<PackageRow> rows) =>
        PackageFileActions.DownloadInstallersAsync(this, rows, _service.DownloadInstallerAsync);

    private async Task UpgradeWithOptionsAsync(PackageRow package, PackageInstallOptions options)
    {
        var outcome = await _service.UpgradeAsync(package, options, CancellationToken.None);
        await FinishAsync("atualização(ões)", [outcome]);
    }

    private async Task RunUpgradeAsync(
        List<PackageRow> rows, Func<PackageRow, PackageInstallOptions, PackageInstallOptions>? adjust = null)
    {
        if (rows.Count > 0)
            await FinishAsync("atualização(ões)", await _service.UpgradeAsync(rows, CancellationToken.None, adjust));
    }

    // Todas as linhas vêm marcadas: desinstalar exige confirmação.
    private async Task UninstallAsync(List<PackageRow> rows)
    {
        if (rows.Count == 0 || !await ConfirmUninstallAsync(rows))
            return;

        await FinishAsync("desinstalação(ões)", await _service.UninstallAsync(rows, CancellationToken.None));
    }

    private async Task UninstallThenUpdateAsync(PackageRow? package)
    {
        if (package is null || !await ConfirmUninstallAsync([package]))
            return;

        await FinishAsync("operação(ões)", [await _service.UninstallThenUpdateAsync(package, CancellationToken.None)]);
    }

    private Task<bool> ConfirmUninstallAsync(List<PackageRow> rows) => MessageDialog.ShowAsync(
        this,
        "Desinstalar pacotes",
        rows.Count == 1
            ? $"Desinstalar {rows[0].Name}?"
            : $"Desinstalar {rows.Count} pacotes?\n{string.Join('\n', rows.Take(10).Select(row => "- " + row.Name))}",
        "Desinstalar");

    private async Task FinishAsync(string what, IReadOnlyList<PackageOperationOutcome> outcomes)
    {
        if (outcomes.Count == 0)
            return;

        OperationFinished?.Invoke();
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
        var rows = CheckedRows();
        if (rows.Count == 0 || !await MessageDialog.ShowAsync(this, "Ignorar atualizações",
                $"Ignorar todas as atualizações futuras de {rows.Count} pacote(s)?", "Ignorar"))
            return;

        await ChangeRulesAsync(store => store.Ignore(rows));
    }

    private async Task ChangeRulesAsync(Action<IgnoredUpdatesStore> change)
    {
        try
        {
            change(_service.Ignored);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await MessageDialog.ShowAsync(this, "Ignorar atualizações",
                $"Não foi possível salvar a lista de atualizações ignoradas: {e.Message}");
            return;
        }

        ViewModel.TriggerReload();
    }

    private async Task ManageIgnoredAsync()
    {
        if (await ManageIgnoredUpdatesDialog.ShowAsync(this, _service.Ignored))
            ViewModel.TriggerReload();
    }

    /// <summary>Copia o comando de atualização do provedor e mostra as instruções.</summary>
    private async Task ManualUpdateAsync(PackageRow? package)
    {
        if (package is null)
            return;

        var command = package.Identity.ProviderId switch
        {
            "winget" => $"winget upgrade --id {package.Id} --exact",
            "msstore" => $"winget upgrade --id {package.Id} --exact --source msstore",
            "choco" => $"choco upgrade {package.Id}",
            _ => null,
        };
        if (command is null)
        {
            await MessageDialog.ShowAsync(this, "Atualização manual", "Este provedor não oferece atualização manual por comando.");
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
            await clipboard.SetTextAsync(command);
        await MessageDialog.ShowAsync(this, "Atualização manual",
            (clipboard is null ? "Execute no terminal:" : "O comando foi copiado. Execute-o no terminal:") + $"\n\n{command}");
    }
}
