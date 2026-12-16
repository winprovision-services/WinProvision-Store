using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Providers.Provisioning.Office;

namespace WinProvision.Gui.Features.Office;

/// <summary>Item de lista suspensa: o valor enviado ao ODT e o texto mostrado.</summary>
public sealed record OfficeChoice(string Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Aplicativo do Office: ligado instala, desligado vira <c>ExcludeApp</c> no XML.</summary>
public sealed partial class OfficeAppToggle(string id) : ObservableObject
{
    public string Id { get; } = id;

    [ObservableProperty]
    private bool _isIncluded = true;
}

/// <summary>As duas ações do motor que alteram o disco ou o sistema.</summary>
public sealed record OfficeActions(
    Func<OfficeDeploymentToolSource, OfficeDeploymentPlan, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> Install,
    Func<OfficeDeploymentToolSource, OfficeDeploymentPlan, string, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> Download);

/// <summary>
/// Página Office (BLOCO-86): monta um <see cref="OfficeDeploymentPlan"/> e chama o motor do BLOCO-85 para instalar,
/// baixar o cache offline ou exportar o <c>configuration.xml</c>.
/// </summary>
public sealed partial class OfficeViewModel : ObservableObject
{
    private readonly OfficeActions _actions;
    private readonly Func<string, Task<bool>> _confirmInstall;
    private CancellationTokenSource? _running;

    public OfficeViewModel(
        OfficeActions actions,
        Func<string, Task<bool>> confirmInstall,
        string? toolUrl = null,
        string? toolSha256 = null)
    {
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _confirmInstall = confirmInstall ?? throw new ArgumentNullException(nameof(confirmInstall));
        Products = [.. OfficeCatalog.Products.Select(p => new OfficeChoice(p.ProductId, p.DisplayName))];
        Apps = [.. OfficeCatalog.Apps.Select(app => new OfficeAppToggle(app))];
        _selectedProduct = Products[0];
        _selectedArchitecture = Architectures[0];
        _selectedChannel = ChannelFor(Products[0]);
        _selectedLanguage = Languages[0];
        _toolUrl = toolUrl ?? string.Empty;
        _toolSha256 = toolSha256 ?? string.Empty;
        InstallCommand = new AsyncRelayCommand(InstallAsync, () => !IsBusy);
        CancelCommand = new RelayCommand(() => _running?.Cancel(), () => IsBusy);
    }

    public IReadOnlyList<OfficeChoice> Products { get; }

    public IReadOnlyList<OfficeChoice> Architectures { get; } = [new("64", "64 bits (x64)"), new("32", "32 bits (x86)")];

    public IReadOnlyList<OfficeChoice> Channels { get; } =
    [
        new("Current", "Canal Atual"),
        new("MonthlyEnterprise", "Canal Empresarial Mensal"),
        new("SemiAnnual", "Canal Empresarial Semestral"),
        new("PerpetualVL2024", "LTSC 2024"),
        new("PerpetualVL2021", "LTSC 2021"),
    ];

    public IReadOnlyList<OfficeChoice> Languages { get; } =
        [new("pt-br", "Português (Brasil)"), new("en-us", "Inglês (Estados Unidos)"), new("MatchOS", "O mesmo do Windows")];

    public IReadOnlyList<OfficeAppToggle> Apps { get; }

    public IAsyncRelayCommand InstallCommand { get; }

    public IRelayCommand CancelCommand { get; }

    [ObservableProperty]
    private OfficeChoice _selectedProduct;

    [ObservableProperty]
    private OfficeChoice _selectedArchitecture;

    [ObservableProperty]
    private OfficeChoice _selectedChannel;

    [ObservableProperty]
    private OfficeChoice _selectedLanguage;

    [ObservableProperty]
    private bool _removeMsi;

    [ObservableProperty]
    private bool _updatesEnabled = true;

    [ObservableProperty]
    private string _toolUrl;

    [ObservableProperty]
    private string _toolSha256;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    // Cada produto tem seu canal (LTSC não aceita "Current"); trocar o produto volta ao canal dele.
    partial void OnSelectedProductChanged(OfficeChoice value) => SelectedChannel = ChannelFor(value);

    partial void OnIsBusyChanged(bool value)
    {
        InstallCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    public OfficeDeploymentPlan BuildPlan() => new(
        SelectedProduct.Value,
        [SelectedLanguage.Value],
        [.. Apps.Where(app => !app.IsIncluded).Select(app => app.Id)],
        SelectedChannel.Value,
        SelectedArchitecture.Value,
        RemoveMsi,
        UpdatesEnabled);

    public async Task InstallAsync()
    {
        if (IsBusy || Tool() is not { } tool)
            return;

        var plan = BuildPlan();
        if (!await _confirmInstall(
                $"{SelectedProduct.Label} será instalado agora, em silêncio. Feche os programas do Office antes de continuar."))
            return;

        await RunAsync("Instalando o Office…", "Office instalado.",
            (progress, ct) => _actions.Install(tool, plan, progress, ct));
    }

    /// <summary>Gera o cache offline na pasta escolhida (compartilhável pela página LAN).</summary>
    public async Task DownloadAsync(string folder)
    {
        if (IsBusy || Tool() is not { } tool)
            return;

        var plan = BuildPlan();
        await RunAsync("Baixando os arquivos do Office…", $"Arquivos do Office baixados em {folder}.",
            (progress, ct) => _actions.Download(tool, plan, folder, progress, ct));
    }

    public async Task ExportAsync(string path)
    {
        var xml = OfficeConfigurationBuilder.Build(BuildPlan());
        if (!xml.IsSuccess || xml.Value is null)
        {
            StatusMessage = xml.Message ?? "Configuração do Office inválida.";
            return;
        }

        try
        {
            await File.WriteAllTextAsync(path, xml.Value);
            StatusMessage = $"Configuração gravada em {path}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = $"Não foi possível gravar o arquivo: {ex.Message}";
        }
    }

    private OfficeChoice ChannelFor(OfficeChoice product) =>
        Channels.First(channel => channel.Value == OfficeCatalog.DefaultChannel(product.Value));

    // O setup.exe roda elevado: a origem do ODT e o SHA-256 são sempre explícitos, como na CLI.
    private OfficeDeploymentToolSource? Tool()
    {
        if (Uri.TryCreate(ToolUrl.Trim(), UriKind.Absolute, out var url) && !string.IsNullOrWhiteSpace(ToolSha256))
            return new OfficeDeploymentToolSource(url, ToolSha256.Trim());

        StatusMessage = "Informe o endereço HTTPS e o SHA-256 do Office Deployment Tool.";
        return null;
    }

    private async Task RunAsync(
        string starting,
        string succeeded,
        Func<IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> action)
    {
        using var cancellation = new CancellationTokenSource();
        _running = cancellation;
        IsBusy = true;
        StatusMessage = starting;
        var progress = new Progress<OperationProgress>(step =>
        {
            // Progress<T> entrega depois: um aviso atrasado não pode apagar o resultado final.
            if (IsBusy && step.Message is { } message)
                StatusMessage = message;
        });
        try
        {
            var result = await action(progress, cancellation.Token);
            IsBusy = false;
            StatusMessage = result.IsSuccess ? succeeded : result.Message ?? "A operação do Office falhou.";
        }
        catch (OperationCanceledException)
        {
            IsBusy = false;
            StatusMessage = "Operação cancelada.";
        }
        finally
        {
            IsBusy = false;
            _running = null;
        }
    }
}
