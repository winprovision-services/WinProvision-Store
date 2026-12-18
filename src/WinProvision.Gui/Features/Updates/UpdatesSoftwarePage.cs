// Porte adaptado de UniGetUI.Avalonia.Views.SoftwarePages.SoftwareUpdatesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Mesma barra de ferramentas, menu de botão e menu de contexto, ligados ao motor do WinProvision Store.
using WinProvision.Platform.Localization;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Features.Manual;
using WinProvision.Core.Storage;
using System.Diagnostics;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Updates;

public sealed class UpdatesSoftwarePage : AbstractPackagesPage
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Icons/Symbols/";
    private static string Title => Localizer.T("Software updates");

    private readonly UpdatesPackagesService _service;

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
        PackagesAreCheckedByDefault = false,
        ShowLastLoadTime = true,
        LoadRows = (_, cancellationToken) => service.LoadAsync(cancellationToken),
        NoPackages_IconPath = "checkmark_circle_20_regular.svg",
        NoPackages_BackgroundText = Localizer.T("Yay! No updates were found."),
        NoPackages_SubtitleText_Base = Localizer.T("Everything is up to date"),
        MainSubtitle_StillLoading = Localizer.T("Loading packages"),
        NoMatches_BackgroundText = Localizer.T("No results match the criteria"),
    };

    /// <summary>Instalação automática: atualiza as linhas informadas e recarrega a lista.</summary>
    /// <summary>Usado pela atualização automática: entra na fila atrás dos pedidos do usuário.</summary>
    public Task UpdatePackagesAsync(List<PackageRow> rows) => RunUpgradeAsync(rows, background: true);

    protected override PageRecipe CreateRecipe() => new()
    {
        MainButton = new(Symbols + "arrow_sync_20_regular.svg", Localizer.T("Update selection"), () => RunUpgradeAsync(CheckedRows()))
        {
            Menu =
            [
                new(Localizer.T("Update as administrator"), () => RunUpgradeAsync(CheckedRows(), AsAdmin)),
                new(Localizer.T("Skip integrity checks"), () => RunUpgradeAsync(CheckedRows(), SkipHash)),
                new(Localizer.T("Interactive update"), () => RunUpgradeAsync(CheckedRows(), Interactive)),
                MainMenuItem.Separator,
                new(Localizer.T("Download selected installers"), () => DownloadAsync(CheckedRows())),
                MainMenuItem.Separator,
                new(Localizer.T("Uninstall selected packages"), () => UninstallAsync(CheckedRows())),
            ],
        },
        Toolbar =
        [
            ToolbarItem.Separator,
            new(Symbols + "options_20_regular.svg", Localizer.T("Update options"))
                { Run = () => _ = ShowOptionsAsync(SelectedItem), CanExecute = () => HasSelectedItem, ShowLabel = false },
            ToolbarItem.Separator,
            new(Symbols + "window_console_20_regular.svg", Localizer.T("Manual update"))
                { Run = () => _ = ManualOperations.LaunchAsync(this, SelectedItem, ManualOperationKind.Update), CanExecute = () => HasSelectedItem },
            ToolbarItem.Separator,
            new(Symbols + "info_20_regular.svg", Localizer.T("Package details"))
                { Run = () => _ = ShowDetailsAsync(SelectedItem), CanExecute = () => HasSelectedItem, ShowLabel = false },
            ToolbarItem.Separator,
            new("prohibited_20_regular.svg", Localizer.T("Ignore selected packages"))
                { Run = () => _ = IgnoreSelectionAsync(), CanExecute = () => HasCheckedPackages },
            new("list_20_regular.svg", Localizer.T("Manage ignored updates")) { Run = () => _ = ManageIgnoredAsync() },
            ToolbarItem.Separator,
            new("document_20_regular.svg", Localizer.T("Export to CSV"))
                { Run = () => _ = PackageFileActions.ExportCsvAsync(this, VisibleRows(), "atualizacoes.csv") },
        ],
        // Mesmos itens e ordem do UniGetUI. O que cada gerenciador suporta: a Microsoft Store não tem elevação,
        // modo interativo nem hash; só o WinGet baixa.
        RowMenu =
        [
            new(Localizer.T("Update"), "arrow_sync_20_regular.svg", () => RunUpgradeAsync(Focused())) { Shortcut = MainActionShortcut },
            RowMenuItem.Separator,
            new(Localizer.T("Update options"), Symbols + "options_20_regular.svg", () => ShowOptionsAsync(SelectedItem)) { Shortcut = OptionsShortcut },
            new(Localizer.T("Manual update"), Symbols + "window_console_20_regular.svg",
                () => ManualOperations.LaunchAsync(this, SelectedItem, ManualOperationKind.Update)),
            new(Localizer.T("Open install location"), "folder_open_16_regular.svg", () => OpenInstallLocationAsync(SelectedItem))
                { IsEnabledAsync = async package => await _service.GetInstallLocationAsync(package) is not null },
            RowMenuItem.Separator,
            new(Localizer.T("Update as administrator"), Symbols + "shield_20_regular.svg", () => RunUpgradeAsync(Focused(), AsAdmin))
                { IsEnabled = SupportsAdmin },
            new(Localizer.T("Interactive update"), Symbols + "cursor_click_20_regular.svg", () => RunUpgradeAsync(Focused(), Interactive))
                { IsEnabled = SupportsAdmin },
            new(Localizer.T("Skip hash check"), Symbols + "shield_error_20_regular.svg", () => RunUpgradeAsync(Focused(), SkipHash))
                { IsEnabled = SupportsAdmin },
            new(Localizer.T("Download installer"), Symbols + "arrow_download_20_regular.svg", () => DownloadAsync(Focused()))
                { IsEnabled = package => package.Identity.ProviderId == "winget" },
            RowMenuItem.Separator,
            new(Localizer.T("Uninstall the package and then update"), "arrow_undo_16_regular.svg", () => UninstallThenUpdateAsync(SelectedItem)),
            new(Localizer.T("Uninstall package"), "dismiss_16_regular.svg", () => UninstallAsync(Focused())),
            RowMenuItem.Separator,
            new(Localizer.T("Ignore updates for this package"), "prohibited_20_regular.svg", () => ChangeRulesAsync(store => store.Ignore(Focused()))),
            new(Localizer.T("Skip this version"), "eye_off_20_regular.svg", () => ChangeRulesAsync(store =>
            {
                if (SelectedItem is { } package)
                    store.SkipVersion(package);
            })),
            new(Localizer.T("Pause updates for"), "clock_20_regular.svg") { Children = PauseItems() },
            RowMenuItem.Separator,
            new(Localizer.T("Release notes"), "info_20_regular.svg", () => ShowReleaseNotesAsync(SelectedItem))
                { IsEnabledAsync = HasReleaseNotesAsync },
            new(Localizer.T("Package details"), Symbols + "info_20_regular.svg", () => ShowDetailsAsync(SelectedItem)) { Shortcut = DetailsShortcut },
        ],
        RowAction = package => RunUpgradeAsync([package]),
        HasDetailsPane = true,
        Details = DetailsActions,
        Options = ShowOptionsAsync,
    };

    private RowMenuItem[] PauseItems() =>
    [
        .. new[]
        {
            (Localizer.T("1 day"), 1), (Localizer.T("3 days"), 3), (Localizer.T("1 week"), 7), (Localizer.T("2 weeks"), 14),
            (Localizer.T("4 weeks"), 28), (Localizer.T("3 months"), 84), (Localizer.T("6 months"), 168), (Localizer.T("1 year"), 336),
        }.Select(option => new RowMenuItem(option.Item1, null, () => ChangeRulesAsync(store =>
        {
            if (SelectedItem is { } package)
                store.Pause(package, option.Item2);
        }))),
    ];

    private static bool SupportsAdmin(PackageRow package) => package.Identity.ProviderId is "winget" or "chocolatey";

    private async Task OpenInstallLocationAsync(PackageRow? package)
    {
        if (package is not null && await _service.GetInstallLocationAsync(package) is { } folder && Directory.Exists(folder))
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }

    private async Task<bool> HasReleaseNotesAsync(PackageRow package)
    {
        var details = await _service.GetDetailsAsync(package.Identity, CancellationToken.None);
        return details.Value is { } value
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
            await ShowDetailsAsync(package);
    }

    private Task ShowDetailsAsync(PackageRow? package) =>
        package is null ? Task.CompletedTask : PackageDetailsDialog.ShowAsync(this, package, DetailsActions(package));

    private PackageDetailsActions DetailsActions(PackageRow package) => new(
        PackageDetailsRole.Update,
        ShowInstallOptions: true,
        RunMainAction: options => UpgradeWithOptionsAsync(package, options),
        LoadDetails: _service.GetDetailsAsync)
    {
        DownloadInstaller = _service.DownloadInstallerAsync,
    };

    private async Task ShowOptionsAsync(PackageRow? package)
    {
        if (package is null)
            return;

        var choice = await InstallOptionsDialog.ShowAsync(this, package, proceedLabel: Localizer.T("Update"),
            kind: ManualOperationKind.Update);
        if (choice is { Proceed: true })
            await UpgradeWithOptionsAsync(package, choice.Options);
    }

    // ─── Ações da página ────────────────────────────────────────────────────
    private static InstallOptions AsAdmin(PackageRow row, InstallOptions options) =>
        options with { RunElevated = true };

    private static InstallOptions Interactive(PackageRow row, InstallOptions options) =>
        options with { Silent = false };

    private static InstallOptions SkipHash(PackageRow row, InstallOptions options) =>
        options with { SkipHashCheck = true };

    private Task DownloadAsync(List<PackageRow> rows) =>
        PackageFileActions.DownloadInstallersAsync(this, rows, _service.DownloadInstallerAsync);

    private async Task UpgradeWithOptionsAsync(PackageRow package, InstallOptions options)
    {
        var outcome = await _service.UpgradeAsync(package, options, CancellationToken.None);
        await FinishAsync(Localizer.T("update(s)"), [outcome]);
    }

    private async Task RunUpgradeAsync(
        List<PackageRow> rows, Func<PackageRow, InstallOptions, InstallOptions>? adjust = null, bool background = false)
    {
        if (rows.Count > 0)
            await FinishAsync(Localizer.T("update(s)"), await _service.UpgradeAsync(rows, CancellationToken.None, adjust, background));
    }

    // Todas as linhas vêm marcadas: desinstalar exige confirmação.
    private async Task UninstallAsync(List<PackageRow> rows)
    {
        if (rows.Count == 0 || !await ConfirmUninstallAsync(rows))
            return;

        await FinishAsync(Localizer.T("uninstall(s)"), await _service.UninstallAsync(rows, CancellationToken.None));
    }

    private async Task UninstallThenUpdateAsync(PackageRow? package)
    {
        if (package is null || !await ConfirmUninstallAsync([package]))
            return;

        await FinishAsync(Localizer.T("operation(s)"), [await _service.UninstallThenUpdateAsync(package, CancellationToken.None)]);
    }

    private Task<bool> ConfirmUninstallAsync(List<PackageRow> rows) => MessageDialog.ShowAsync(
        this,
        Localizer.T("Uninstall packages"),
        rows.Count == 1
            ? string.Format(Localizer.T("Uninstall {0}?"), rows[0].Name)
            : string.Format(Localizer.T("Uninstall {0} packages?"), rows.Count) + "\n" + string.Join('\n', rows.Take(10).Select(row => "- " + row.Name)),
        Localizer.T("Uninstall"));

    private async Task FinishAsync(string what, IReadOnlyList<PackageOperationOutcome> outcomes)
    {
        if (outcomes.Count == 0)
            return;

        OperationFinished?.Invoke();

        // Sucesso sai da lista agora; a nova verificação roda em seguida só para confirmar o índice.
        var succeeded = outcomes.Where(outcome => outcome.Result.IsSuccess).Select(outcome => outcome.Package).ToList();
        if (succeeded.Count > 0)
            _service.MarkUpdated(succeeded);
        ViewModel.RemoveRows(succeeded);
        ViewModel.TriggerReload();

        var failed = outcomes.Where(outcome => !outcome.Result.IsSuccess).ToList();
        if (failed.Count == 0)
            return;

        var lines = failed.Take(5).Select(outcome =>
            $"- {outcome.Package.Name}: {outcome.Result.Message ?? outcome.Result.ErrorCode.ToString()}");
        await MessageDialog.ShowAsync(this, Title,
            string.Format(Localizer.T("{0} of {1} {2} failed:"), failed.Count, outcomes.Count, what) + "\n" + string.Join('\n', lines));
    }

    private async Task IgnoreSelectionAsync()
    {
        var rows = CheckedRows();
        if (rows.Count == 0 || !await MessageDialog.ShowAsync(this, Localizer.T("Ignore updates"),
                string.Format(Localizer.T("Ignore all future updates for {0} package(s)?"), rows.Count), Localizer.T("Ignore")))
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
            await MessageDialog.ShowAsync(this, Localizer.T("Ignore updates"),
                string.Format(Localizer.T("Could not save the ignored updates list: {0}"), e.Message));
            return;
        }

        ViewModel.TriggerReload();
    }

    private async Task ManageIgnoredAsync()
    {
        if (await ManageIgnoredUpdatesDialog.ShowAsync(this, _service.Ignored))
            ViewModel.TriggerReload();
    }
}
