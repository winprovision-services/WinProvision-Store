// Estrutura inspirada em UniGetUI.Avalonia.Views.SoftwarePages.InstalledPackagesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-33).
// Pacotes instalados de todos os provedores: desinstalar seleção (com confirmação) e exportar CSV.
using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;

namespace WinProvision.Gui.Features.Installed;

public sealed class InstalledSoftwarePage : AbstractPackagesPage
{
    private readonly InstalledPackagesService _service;

    public InstalledSoftwarePage(InstalledPackagesService service) : base(CreateData(service))
    {
        _service = service;
    }

    /// <summary>Disparado depois de cada desinstalação, para a barra de operações.</summary>
    public event Action? OperationFinished;

    private static PackagesPageData CreateData(InstalledPackagesService service) => new()
    {
        PageName = "InstalledPackages",
        PageTitle = "Instalados",
        IconName = "apps_20_regular.svg",
        LoadRows = (_, cancellationToken) => service.LoadAsync(cancellationToken),
        NoPackages_BackgroundText = "Nenhum pacote instalado encontrado",
        NoPackages_SubtitleText_Base = "Os pacotes instalados de todos os provedores aparecem aqui",
        MainSubtitle_StillLoading = "Listando pacotes instalados",
        NoMatches_BackgroundText = "Nenhum pacote instalado corresponde a esta busca",
    };

    protected override void GenerateToolBar(PackagesPageViewModel vm)
    {
        SetMainButtonState(enabled: true, showDropdown: false);
        SetMainButton("dismiss_16_regular.svg", "Desinstalar seleção", () => _ = UninstallSelectionAsync());
        EnableMainButtonWhenPackagesChecked();

        vm.AddToolbarButton("document_20_regular.svg", "Exportar", () => _ = ExportAsync());
    }

    // Sem ação padrão ao pressionar Enter: desinstalar exige a seleção e a confirmação do botão.
    protected override void PerformMainPackageAction(PackageRow? package) { }

    protected override bool SupportsDetailsPane => true;

    protected override Avalonia.Controls.Control? CreateDetailsPaneView(PackageRow package) =>
        new PackageDetailsView(package, DetailsActions(package), embedded: true);

    protected override Task ShowDetailsForPackage(PackageRow? package) =>
        package is null ? Task.CompletedTask : PackageDetailsDialog.ShowAsync(this, package, DetailsActions(package));

    private PackageDetailsActions DetailsActions(PackageRow package) => new(
        PackageDetailsRole.Uninstall,
        ShowInstallOptions: false,
        AllowVersion: false,
        RunMainAction: options => UninstallSingleAsync(package, options),
        LoadDetails: _service.GetDetailsAsync)
    {
        DownloadInstaller = _service.DownloadInstallerAsync,
        Confirm = anchor => MessageDialog.ShowAsync(anchor, "Desinstalar",
            $"Desinstalar {package.Name}? Esta ação remove o pacote do sistema.", confirmLabel: "Desinstalar"),
    };

    private async Task UninstallSingleAsync(PackageRow package, PackageInstallOptions options)
    {
        var outcomes = await _service.UninstallAsync([package], CancellationToken.None, options);
        OperationFinished?.Invoke();

        var failed = outcomes.FirstOrDefault(outcome => !outcome.Result.IsSuccess);
        if (failed is not null)
            await MessageDialog.ShowAsync(this, "Desinstalar",
                $"Falha ao desinstalar {package.Name}: {failed.Result.Message ?? failed.Result.ErrorCode.ToString()}");
    }

    // Opções de desinstalação (escopo, silencioso) não estão no contrato de desinstalação do motor ainda;
    // o botão de opções fica sem ação nesta página.
    protected override Task ShowInstallationOptionsForPackage(PackageRow? package) => Task.CompletedTask;

    private async Task UninstallSelectionAsync()
    {
        var rows = ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();
        if (rows.Count == 0)
            return;

        var confirmed = await MessageDialog.ShowAsync(
            this,
            "Desinstalar pacotes",
            $"Desinstalar {rows.Count} pacote(s)? Esta ação não pode ser desfeita pelo WinProvision.",
            "Desinstalar");
        if (!confirmed)
            return;

        var outcomes = await _service.UninstallAsync(rows, CancellationToken.None);
        OperationFinished?.Invoke();

        var failed = outcomes.Where(outcome => !outcome.Result.IsSuccess).ToList();
        if (failed.Count > 0)
        {
            var lines = failed.Take(5).Select(outcome =>
                $"- {outcome.Package.Name}: {outcome.Result.Message ?? outcome.Result.ErrorCode.ToString()}");
            await MessageDialog.ShowAsync(this, "Desinstalar pacotes",
                $"{failed.Count} de {outcomes.Count} desinstalação(ões) falharam:\n{string.Join('\n', lines)}");
        }

        ViewModel.TriggerReload();
    }

    private async Task ExportAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
            return;

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar pacotes instalados",
            SuggestedFileName = "pacotes-instalados.csv",
            DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
        });
        if (file is null)
            return;

        // Exporta o que está na lista (com a busca aplicada), não o total carregado.
        var rows = ViewModel.FilteredPackages.Select(wrapper => wrapper.Package).ToList();
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(PackageCsvWriter.Build(rows));
        try
        {
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await MessageDialog.ShowAsync(this, "Exportar pacotes", $"Não foi possível gravar o arquivo: {e.Message}");
        }
    }
}
