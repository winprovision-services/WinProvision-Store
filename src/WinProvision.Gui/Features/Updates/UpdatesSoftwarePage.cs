// Estrutura inspirada em UniGetUI.Avalonia.Views.SoftwarePages.SoftwareUpdatesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-33).
// Atualizações de todos os provedores: atualizar seleção, atualizar tudo e ignorar a versão nova.
// Detalhes e opções de instalação abrem em diálogos próprios (BLOCO-34).
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;

namespace WinProvision.Gui.Features.Updates;

public sealed class UpdatesSoftwarePage : AbstractPackagesPage
{
    private readonly UpdatesPackagesService _service;

    public UpdatesSoftwarePage(UpdatesPackagesService service) : base(CreateData(service))
    {
        _service = service;
        service.CountChanged += count => UpdatesCountChanged?.Invoke(count);
    }

    /// <summary>Número de atualizações carregadas (sem as ignoradas), para o badge da barra lateral.</summary>
    public event Action<int>? UpdatesCountChanged;

    /// <summary>Disparado depois de cada atualização, para a barra de operações.</summary>
    public event Action? OperationFinished;

    private static PackagesPageData CreateData(UpdatesPackagesService service) => new()
    {
        PageName = "UpdatesPackages",
        PageTitle = "Atualizações",
        IconName = "arrow_sync_20_regular.svg",
        RoleIsUpdateLike = true,
        PackagesAreCheckedByDefault = true,
        LoadRows = (_, cancellationToken) => service.LoadAsync(cancellationToken),
        NoPackages_BackgroundText = "Tudo está atualizado",
        NoPackages_SubtitleText_Base = "Nenhuma atualização disponível nos provedores",
        MainSubtitle_StillLoading = "Verificando atualizações",
        NoMatches_BackgroundText = "Nenhuma atualização corresponde a esta busca",
    };

    protected override void GenerateToolBar(PackagesPageViewModel vm)
    {
        SetMainButtonState(enabled: true, showDropdown: false);
        SetMainButton("arrow_sync_20_regular.svg", "Atualizar seleção", () => _ = RunUpgradeAsync(CheckedRows()));
        EnableMainButtonWhenPackagesChecked();

        var updateAll = vm.AddToolbarButton("arrow_sync_circle_20_regular.svg", "Atualizar tudo", () => _ = UpgradeAllAsync());
        EnableWhen(updateAll, () => _service.LastLoaded.Count > 0);

        var ignore = vm.AddToolbarButton("prohibited_20_regular.svg", "Ignorar seleção", () => _ = IgnoreSelectionAsync());
        EnableWhen(ignore, () => HasCheckedPackages);
    }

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
        if (options is null)
            return;

        await UpgradeWithOptionsAsync(package, options);
    }

    private async Task UpgradeWithOptionsAsync(PackageRow package, PackageInstallOptions options)
    {
        var outcome = await _service.UpgradeAsync(package, options, CancellationToken.None);
        OperationFinished?.Invoke();
        if (!outcome.Result.IsSuccess)
            await MessageDialog.ShowAsync(this, "Atualizações",
                $"Falha ao atualizar {package.Name}: {outcome.Result.Message ?? outcome.Result.ErrorCode.ToString()}");

        ViewModel.TriggerReload();
    }

    private List<PackageRow> CheckedRows() =>
        ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();

    private async Task UpgradeAllAsync()
    {
        var rows = _service.LastLoaded.ToList();
        if (rows.Count == 0)
            return;

        var confirmed = await MessageDialog.ShowAsync(
            this, "Atualizar tudo", $"Atualizar {rows.Count} pacote(s) de todos os provedores?", "Atualizar tudo");
        if (confirmed)
            await RunUpgradeAsync(rows);
    }

    private async Task IgnoreSelectionAsync()
    {
        var rows = CheckedRows();
        if (rows.Count == 0)
            return;

        try
        {
            _service.Ignore(rows);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await MessageDialog.ShowAsync(this, "Ignorar atualizações",
                $"Não foi possível salvar a lista de atualizações ignoradas: {e.Message}");
            return;
        }

        ViewModel.TriggerReload();
    }

    private async Task RunUpgradeAsync(List<PackageRow> rows)
    {
        if (rows.Count == 0)
            return;

        var outcomes = await _service.UpgradeAsync(rows, CancellationToken.None);
        OperationFinished?.Invoke();

        var failed = outcomes.Where(outcome => !outcome.Result.IsSuccess).ToList();
        if (failed.Count > 0)
        {
            var lines = failed.Take(5).Select(outcome =>
                $"- {outcome.Package.Name}: {outcome.Result.Message ?? outcome.Result.ErrorCode.ToString()}");
            await MessageDialog.ShowAsync(this, "Atualizações",
                $"{failed.Count} de {outcomes.Count} atualização(ões) falharam:\n{string.Join('\n', lines)}");
        }

        ViewModel.TriggerReload();
    }
}
