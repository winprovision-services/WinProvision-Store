// Porte adaptado de UniGetUI.Avalonia.Views.SoftwarePages.InstalledPackagesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Mesma barra de ferramentas, menu de botão e menu de contexto, ligados ao motor do WinProvision Store.
using WinProvision.Contracts.Packages;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using WinProvision.Gui.Features.Manual;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using IgnoredUpdatesStore = WinProvision.Core.Storage.IgnoredUpdatesStore;

namespace WinProvision.Gui.Features.Installed;

public sealed class InstalledSoftwarePage : AbstractPackagesPage
{
    private const string Symbols = "avares://WinProvision.Gui/Assets/Symbols/";
    private const string Title = "Pacotes Instalados";

    private readonly InstalledPackagesService _service;
    private readonly UpdatesPackagesService _updates;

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

    protected override PageRecipe CreateRecipe() => new()
    {
        MainButton = new("dismiss_16_regular.svg", "Desinstalar seleção", () => UninstallAsync(CheckedRows()))
        {
            Menu =
            [
                new("Desinstalar como administrador", () => UninstallAsync(CheckedRows(), AsAdmin)),
                new("Desinstalação interativa", () => UninstallAsync(CheckedRows(), Interactive)),
                MainMenuItem.Separator,
                new("Baixar instaladores selecionados", () => DownloadAsync(CheckedRows().Where(CanDownload).ToList())),
            ],
        },
        Toolbar =
        [
            ToolbarItem.Separator,
            new(Symbols + "options_20_regular.svg", "Opções de desinstalação")
                { Run = () => _ = ShowOptionsAsync(SelectedItem), CanExecute = () => SelectedItem is { } package && !IsLocal(package), ShowLabel = false },
            ToolbarItem.Separator,
            new(Symbols + "window_console_20_regular.svg", "Desinstalação manual")
            {
                Run = () => _ = ManualOperations.LaunchAsync(this, SelectedItem, ManualOperationKind.Uninstall),
                CanExecute = () => SelectedItem is { } package && !IsLocal(package),
            },
            ToolbarItem.Separator,
            new(Symbols + "info_20_regular.svg", "Detalhes do pacote")
                { Run = () => _ = ShowDetailsAsync(), CanExecute = () => HasSelectedItem, ShowLabel = false },
            ToolbarItem.Separator,
            new("prohibited_20_regular.svg", "Ignorar pacotes selecionados")
                { Run = () => _ = IgnoreSelectionAsync(), CanExecute = () => HasCheckedPackages },
            new("list_20_regular.svg", "Gerenciar atualizações ignoradas") { Run = () => _ = ManageIgnoredAsync() },
            ToolbarItem.Separator,
            new("collections_add_20_regular.svg", "Adicionar seleção à coleção")
                { Run = () => AddToBundleRequested?.Invoke(CheckedRows()), CanExecute = () => HasCheckedPackages },
            new("document_20_regular.svg", "Exportar para CSV")
                { Run = () => _ = PackageFileActions.ExportCsvAsync(this, VisibleRows(), "pacotes-instalados.csv") },
        ],
        // Mesmos itens e ordem do UniGetUI. Programas sem fonte (só no registro do Windows) não podem ser
        // baixados nem reinstalados.
        RowMenu =
        [
            new("Desinstalar", "dismiss_16_regular.svg", () => UninstallAsync(Focused())) { Shortcut = MainActionShortcut },
            RowMenuItem.Separator,
            new("Opções de desinstalação", Symbols + "options_20_regular.svg", () => ShowOptionsAsync(SelectedItem))
                { Shortcut = OptionsShortcut, IsEnabled = IsRemote },
            new("Desinstalação manual", Symbols + "window_console_20_regular.svg",
                () => ManualOperations.LaunchAsync(this, SelectedItem, ManualOperationKind.Uninstall)) { IsEnabled = IsRemote },
            new("Abrir local de instalação", "folder_open_16_regular.svg", () => OpenInstallLocationAsync(SelectedItem))
                { IsEnabledAsync = async package => await _service.GetInstallLocationAsync(package) is not null },
            RowMenuItem.Separator,
            new("Desinstalar como administrador", Symbols + "shield_20_regular.svg", () => UninstallAsync(Focused(), AsAdmin))
                { IsEnabled = SupportsAdmin },
            new("Desinstalação interativa", Symbols + "cursor_click_20_regular.svg", () => UninstallAsync(Focused(), Interactive))
                { IsEnabled = SupportsAdmin },
            new("Desinstalar e remover os dados", "dismiss_16_regular.svg",
                () => UninstallAsync(Focused(), options => options with { RemoveData = true }))
                { IsEnabled = package => package.Identity.ProviderId == "winget" },
            RowMenuItem.Separator,
            new("Atualizar", "arrow_sync_20_regular.svg", () => UpdateAsync(SelectedItem, elevated: false))
            {
                IsEnabled = package => Upgradable(package) is not null,
                LabelFor = package => Upgradable(package)?.NewVersion is { } version and not "Unknown"
                    ? $"Atualizar para a versão {version}"
                    : "Atualizar",
            },
            new("Atualizar como administrador", Symbols + "shield_20_regular.svg", () => UpdateAsync(SelectedItem, elevated: true))
                { IsEnabled = package => Upgradable(package) is not null && SupportsAdmin(package) },
            RowMenuItem.Separator,
            new("Baixar instalador", Symbols + "arrow_download_20_regular.svg", () => DownloadAsync(Focused()))
                { IsEnabled = CanDownload },
            RowMenuItem.Separator,
            new("Reinstalar pacote", "arrow_repeat_all_16_regular.svg", () => ReinstallAsync(SelectedItem)) { IsEnabled = IsRemote },
            new("Desinstalar o pacote e depois reinstalar", "arrow_undo_16_regular.svg", () => UninstallThenReinstallAsync(SelectedItem))
                { IsEnabled = IsRemote },
            RowMenuItem.Separator,
            new("Ignorar atualizações deste pacote", "prohibited_20_regular.svg", () => ToggleIgnoreAsync(SelectedItem))
            {
                IsEnabled = IsRemote,
                LabelFor = package => IsIgnored(package)
                    ? "Não ignorar mais as atualizações deste pacote"
                    : "Ignorar atualizações deste pacote",
            },
            RowMenuItem.Separator,
            new("Detalhes do pacote", Symbols + "info_20_regular.svg", ShowDetailsAsync) { Shortcut = DetailsShortcut, IsEnabled = IsRemote },
            new("Copiar link", "link_20_regular.svg", CopyLinkAsync) { IsEnabledAsync = LoadCopyLinkAsync },
        ],
        RowAction = package => UninstallAsync([package]),
        HasDetailsPane = true,
        Details = DetailsActions,
        Options = ShowOptionsAsync,
    };

    // O link copiado é a página oficial do pacote informada pelo gerenciador.
    private async Task<bool> LoadCopyLinkAsync(PackageRow package)
    {
        _copyLink = null;
        if (IsLocal(package))
            return false;

        var details = await _service.GetDetailsAsync(package.Identity, CancellationToken.None);
        var link = Uri.TryCreate(details.Value?.Homepage, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
                ? url.AbsoluteUri
                : null;
        // Uma resposta atrasada de outro pacote não pode trocar o link do menu aberto.
        if (SelectedItem is { } selected && ReferenceEquals(selected, package))
            _copyLink = link;
        return link is not null;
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

    private Task ShowDetailsAsync() => SelectedItem is { } package
        ? PackageDetailsDialog.ShowAsync(this, package, DetailsActions(package))
        : Task.CompletedTask;

    private PackageDetailsActions DetailsActions(PackageRow package) => new(
        PackageDetailsRole.Uninstall,
        ShowInstallOptions: false,
        RunMainAction: async options =>
            await FinishAsync("desinstalação(ões)", await _service.UninstallAsync(package, options, CancellationToken.None)),
        LoadDetails: _service.GetDetailsAsync)
    {
        DownloadInstaller = _service.DownloadInstallerAsync,
        Confirm = anchor => ConfirmUninstallAsync([package], anchor),
    };

    private async Task ShowOptionsAsync(PackageRow? package)
    {
        if (package is null || IsLocal(package))
            return;

        var choice = await InstallOptionsDialog.ShowAsync(this, package, proceedLabel: "Desinstalar",
            kind: ManualOperationKind.Uninstall);
        if (choice is { Proceed: true } && await ConfirmUninstallAsync([package]))
            await FinishAsync("desinstalação(ões)", await _service.UninstallAsync(package, choice.Options, CancellationToken.None));
    }

    // ─── Ações da página ────────────────────────────────────────────────────
    private static InstallOptions AsAdmin(InstallOptions options) => options with { RunElevated = true };

    private static InstallOptions Interactive(InstallOptions options) => options with { Silent = false };

    private static bool IsLocal(PackageRow row) => row.Identity.ProviderId == "winget" && row.Identity.Source is null;

    private static bool IsRemote(PackageRow row) => !IsLocal(row);

    private static bool SupportsAdmin(PackageRow row) => row.Identity.ProviderId is "winget" or "chocolatey";

    private static bool CanDownload(PackageRow row) => row.Identity.ProviderId == "winget" && !IsLocal(row);

    private PackageRow? Upgradable(PackageRow row) =>
        _updates.LastLoaded.FirstOrDefault(item => item.RowKey == row.RowKey);

    private bool IsIgnored(PackageRow row) =>
        _updates.Ignored.Entries.Any(entry => entry.Key == row.RowKey);

    private Task DownloadAsync(List<PackageRow> rows) =>
        PackageFileActions.DownloadInstallersAsync(this, rows, _service.DownloadInstallerAsync);

    // Desinstalar não tem volta: todo caminho (botão, menu, Ctrl+Enter) confirma antes.
    private async Task UninstallAsync(List<PackageRow> rows, Func<InstallOptions, InstallOptions>? adjust = null)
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
}
