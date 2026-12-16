using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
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
/// Motor da página Office: guarda as configurações gerais (as de "Opções de instalação") e monta um
/// <see cref="OfficeDeploymentPlan"/> por produto para instalar, baixar ou exportar o <c>configuration.xml</c>.
/// </summary>
public sealed partial class OfficeViewModel : ObservableObject
{
    private readonly OfficeActions _actions;
    private readonly Func<string, Task<bool>> _confirmInstall;
    private readonly string _defaultToolUrl;
    private readonly string _defaultToolSha256;
    private CancellationTokenSource? _running;

    public OfficeViewModel(
        OfficeActions actions,
        Func<string, Task<bool>> confirmInstall,
        string? toolUrl = null,
        string? toolSha256 = null)
    {
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _confirmInstall = confirmInstall ?? throw new ArgumentNullException(nameof(confirmInstall));
        _defaultToolUrl = toolUrl ?? string.Empty;
        _defaultToolSha256 = toolSha256 ?? string.Empty;
        Apps = [.. OfficeCatalog.Apps.Select(app => new OfficeAppToggle(app))];
        _selectedArchitecture = Architectures[0];
        _selectedChannel = Channels[0];
        _selectedLanguage = Languages[0];
        _toolUrl = _defaultToolUrl;
        _toolSha256 = _defaultToolSha256;
        CancelCommand = new RelayCommand(() => _running?.Cancel(), () => IsBusy);
    }

    public IReadOnlyList<OfficeChoice> Architectures { get; } = [new("64", "64 bits (x64)"), new("32", "32 bits (x86)")];

    public IReadOnlyList<OfficeChoice> Channels { get; } =
    [
        new("", "Automático (conforme o produto)"),
        new("Current", "Canal Atual"),
        new("MonthlyEnterprise", "Canal Empresarial Mensal"),
        new("SemiAnnual", "Canal Empresarial Semestral"),
        new("PerpetualVL2024", "LTSC 2024"),
        new("PerpetualVL2021", "LTSC 2021"),
    ];

    public IReadOnlyList<OfficeChoice> Languages { get; } =
        [new("pt-br", "Português (Brasil)"), new("en-us", "Inglês (Estados Unidos)"), new("MatchOS", "O mesmo do Windows")];

    public IReadOnlyList<OfficeAppToggle> Apps { get; }

    public IRelayCommand CancelCommand { get; }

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

    partial void OnIsBusyChanged(bool value) => CancelCommand.NotifyCanExecuteChanged();

    public void Load(OfficeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SelectedArchitecture = Pick(Architectures, settings.Architecture);
        SelectedChannel = Pick(Channels, settings.Channel);
        SelectedLanguage = Pick(Languages, settings.Language);
        var excluded = settings.ExcludedApps.Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (var app in Apps)
            app.IsIncluded = !excluded.Contains(app.Id);
        RemoveMsi = settings.RemoveMsi;
        UpdatesEnabled = settings.UpdatesEnabled;
        ToolUrl = settings.ToolUrl.Length > 0 ? settings.ToolUrl : _defaultToolUrl;
        ToolSha256 = settings.ToolSha256.Length > 0 ? settings.ToolSha256 : _defaultToolSha256;
    }

    public OfficeSettings ToSettings() => new()
    {
        Architecture = SelectedArchitecture.Value,
        Channel = SelectedChannel.Value,
        Language = SelectedLanguage.Value,
        ExcludedApps = string.Join(',', Excluded()),
        RemoveMsi = RemoveMsi,
        UpdatesEnabled = UpdatesEnabled,
        // O que veio das variáveis de ambiente não é gravado: elas continuam valendo se mudarem.
        ToolUrl = ToolUrl.Trim() == _defaultToolUrl ? "" : ToolUrl.Trim(),
        ToolSha256 = ToolSha256.Trim() == _defaultToolSha256 ? "" : ToolSha256.Trim(),
    };

    /// <summary>Canal que vale para o produto: o escolhido ou, no automático, o do próprio produto.</summary>
    public string ChannelFor(string productId) =>
        SelectedChannel.Value.Length > 0 ? SelectedChannel.Value : OfficeCatalog.DefaultChannel(productId);

    public OfficeDeploymentPlan BuildPlan(string productId) => new(
        productId,
        [SelectedLanguage.Value],
        [.. Excluded()],
        ChannelFor(productId),
        SelectedArchitecture.Value,
        RemoveMsi,
        UpdatesEnabled);

    /// <summary>Instala um produto de cada vez, com uma única confirmação; para na primeira falha.</summary>
    public async Task InstallAsync(IReadOnlyList<string> productIds, Action<string, bool>? working = null)
    {
        if (IsBusy || productIds.Count == 0 || Tool() is not { } tool)
            return;

        var names = string.Join(", ", productIds.Select(Name));
        if (!await _confirmInstall(
                $"{names} será instalado agora, em silêncio. Feche os programas do Office antes de continuar."))
            return;

        await RunAsync("Instalando o Office…", "Office instalado.", productIds, working,
            (id, progress, ct) => _actions.Install(tool, BuildPlan(id), progress, ct));
    }

    /// <summary>Gera o cache offline na pasta escolhida (compartilhável pela página LAN).</summary>
    public async Task DownloadAsync(IReadOnlyList<string> productIds, string folder, Action<string, bool>? working = null)
    {
        if (IsBusy || productIds.Count == 0 || Tool() is not { } tool)
            return;

        await RunAsync("Baixando os arquivos do Office…", $"Arquivos do Office baixados em {folder}.", productIds, working,
            (id, progress, ct) => _actions.Download(tool, BuildPlan(id), folder, progress, ct));
    }

    public async Task ExportAsync(string productId, string path)
    {
        var xml = OfficeConfigurationBuilder.Build(BuildPlan(productId));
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

    private IEnumerable<string> Excluded() => Apps.Where(app => !app.IsIncluded).Select(app => app.Id);

    private static OfficeChoice Pick(IReadOnlyList<OfficeChoice> choices, string value) =>
        choices.FirstOrDefault(choice => choice.Value == value) ?? choices[0];

    private static string Name(string productId) =>
        OfficeCatalog.Products.FirstOrDefault(p => p.ProductId == productId)?.DisplayName ?? productId;

    // O setup.exe roda elevado: a origem do ODT e o SHA-256 são sempre explícitos, como na CLI.
    private OfficeDeploymentToolSource? Tool()
    {
        if (Uri.TryCreate(ToolUrl.Trim(), UriKind.Absolute, out var url) && !string.IsNullOrWhiteSpace(ToolSha256))
            return new OfficeDeploymentToolSource(url, ToolSha256.Trim());

        StatusMessage = "Em Opções de instalação, informe o endereço HTTPS e o SHA-256 do Office Deployment Tool.";
        return null;
    }

    private async Task RunAsync(
        string starting,
        string succeeded,
        IReadOnlyList<string> productIds,
        Action<string, bool>? working,
        Func<string, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> action)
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
        var outcome = succeeded;
        try
        {
            foreach (var id in productIds)
            {
                working?.Invoke(id, true);
                try
                {
                    var result = await action(id, progress, cancellation.Token);
                    if (!result.IsSuccess)
                    {
                        outcome = result.Message ?? "A operação do Office falhou.";
                        break;
                    }
                }
                finally
                {
                    working?.Invoke(id, false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            outcome = "Operação cancelada.";
        }
        finally
        {
            IsBusy = false;
            _running = null;
        }

        StatusMessage = outcome;
    }
}
