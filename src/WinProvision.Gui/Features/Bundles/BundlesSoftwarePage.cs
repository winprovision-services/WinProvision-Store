// Estrutura inspirada em UniGetUI.Avalonia.Views.SoftwarePages.PackageBundlesPage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-34).
// Coleção: abrir e salvar bundles (.ubundle ou JSON do winget), carregar os instalados e instalar a seleção em lote.
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;

namespace WinProvision.Gui.Features.Bundles;

public sealed class BundlesSoftwarePage : AbstractPackagesPage
{
    private readonly BundlesService _service;

    public BundlesSoftwarePage(BundlesService service) : base(CreateData(service))
    {
        _service = service;
    }

    /// <summary>Disparado depois de cada lote instalado, para a barra de operações.</summary>
    public event Action? OperationFinished;

    private static PackagesPageData CreateData(BundlesService service) => new()
    {
        PageName = "Bundles",
        PageTitle = "Coleções",
        IconName = "collections_20_regular.svg",
        DisableAutomaticPackageLoadOnStart = true,
        PackagesAreCheckedByDefault = true,
        LoadRows = (_, _) => Task.FromResult(service.Rows),
        NoPackages_BackgroundText = "Nenhuma coleção aberta",
        NoPackages_SubtitleText_Base = "Abra um arquivo .ubundle ou JSON do winget, ou carregue os instalados",
        MainSubtitle_StillLoading = "Carregando coleção",
        NoMatches_BackgroundText = "Nenhum pacote da coleção corresponde a esta busca",
    };

    protected override void GenerateToolBar(PackagesPageViewModel vm)
    {
        SetMainButtonState(enabled: true, showDropdown: false);
        SetMainButton("arrow_import_20_regular.svg", "Instalar seleção", () => _ = InstallRowsAsync(CheckedRows()));
        EnableMainButtonWhenPackagesChecked();

        vm.AddToolbarButton("folder_open_16_regular.svg", "Abrir coleção", () => _ = OpenAsync());
        vm.AddToolbarButton("document_20_regular.svg", "Salvar coleção", () => _ = SaveAsync());
        vm.AddToolbarButton("archive_20_regular.svg", "Carregar instalados", () => _ = LoadInstalledAsync());
    }

    protected override void PerformMainPackageAction(PackageRow? package)
    {
        if (package is not null)
            _ = InstallRowsAsync([package]);
    }

    // Detalhes abrem na janela própria. Opções de instalação não se aplicam a itens de coleção: cada entrada
    // usa o padrão do provedor, então o botão de opções não faz nada nesta página.
    protected override Task ShowDetailsForPackage(PackageRow? package) =>
        package is null ? Task.CompletedTask : PackageDetailsDialog.ShowAsync(this, package, new PackageDetailsActions(
            MainActionLabel: "Instalar",
            ShowInstallOptions: false,
            AllowVersion: false,
            RunMainAction: _ => InstallRowsAsync([package]),
            LoadDetails: _service.GetDetailsAsync));

    protected override Task ShowInstallationOptionsForPackage(PackageRow? package) => Task.CompletedTask;

    private List<PackageRow> CheckedRows() =>
        ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();

    private async Task OpenAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
            return;

        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir coleção",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Coleções") { Patterns = ["*.ubundle", "*.json"] }],
        });
        if (picked.Count == 0)
            return;

        await using var stream = await picked[0].OpenReadAsync();
        if (stream.CanSeek && stream.Length > BundlesService.MaxBundleBytes)
        {
            await MessageDialog.ShowAsync(this, "Abrir coleção", "O arquivo excede 16 MB e não foi aberto.");
            return;
        }

        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        var result = _service.Load(new ReadOnlyMemory<byte>(memory.GetBuffer(), 0, (int)memory.Length));
        if (!result.IsSuccess)
        {
            await MessageDialog.ShowAsync(this, "Abrir coleção", result.Message ?? "Não foi possível ler a coleção.");
            return;
        }

        ViewModel.TriggerReload();
    }

    private async Task SaveAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null || _service.Rows.Count == 0)
            return;

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Salvar coleção",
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

        // A extensão escolhida define o formato: .ubundle preserva todos os provedores; .json é o schema do winget.
        var format = file.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? BundleFormat.Winget
            : BundleFormat.UniGetUI;
        var (bytes, skipped) = BundlesService.Serialize(_service.Rows, format);

        try
        {
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await MessageDialog.ShowAsync(this, "Salvar coleção", $"Não foi possível gravar o arquivo: {e.Message}");
            return;
        }

        if (skipped > 0)
            await MessageDialog.ShowAsync(this, "Salvar coleção",
                $"{skipped} pacote(s) de provedores que o formato winget não representa foram omitidos. Use .ubundle para mantê-los.");
    }

    private async Task LoadInstalledAsync()
    {
        try
        {
            await _service.SnapshotInstalledAsync(CancellationToken.None);
        }
        catch (InvalidOperationException e)
        {
            await MessageDialog.ShowAsync(this, "Carregar instalados", e.Message);
            return;
        }

        ViewModel.TriggerReload();
    }

    private async Task InstallRowsAsync(List<PackageRow> rows)
    {
        if (rows.Count == 0)
            return;

        var confirmed = await MessageDialog.ShowAsync(
            this, "Instalar coleção", $"Instalar {rows.Count} pacote(s) desta coleção?", "Instalar");
        if (!confirmed)
            return;

        var outcomes = await _service.ApplyAsync(rows, CancellationToken.None);
        OperationFinished?.Invoke();

        var failed = outcomes.Where(outcome => !outcome.Result.IsSuccess).ToList();
        if (failed.Count > 0)
        {
            var lines = failed.Take(5).Select(outcome =>
                $"- {outcome.Package.Name}: {outcome.Result.Message ?? outcome.Result.ErrorCode.ToString()}");
            await MessageDialog.ShowAsync(this, "Instalar coleção",
                $"{failed.Count} de {outcomes.Count} instalação(ões) falharam:\n{string.Join('\n', lines)}");
        }
    }
}
