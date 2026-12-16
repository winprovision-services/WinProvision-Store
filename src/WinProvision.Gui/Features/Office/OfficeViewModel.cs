using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Providers.Provisioning.Office;

namespace WinProvision.Gui.Features.Office;

/// <summary>Item de lista suspensa: o valor enviado ao ODT e o texto mostrado.</summary>
public sealed record OfficeChoice(string Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Aplicativo mostrado como linha. <see cref="ProductId"/> preenchido = produto à parte (Visio, Project).</summary>
public sealed record OfficeApp(string Id, string Name, string? ProductId = null);

/// <summary>As duas ações do motor que alteram o disco ou o sistema.</summary>
public sealed record OfficeActions(
    Func<OfficeDeploymentToolSource, OfficeDeploymentPlan, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> Install,
    Func<OfficeDeploymentToolSource, OfficeDeploymentPlan, string, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> Download);

/// <summary>
/// Motor da página Office: guarda as configurações gerais (as de "Opções de instalação") e monta um
/// <see cref="OfficeDeploymentPlan"/> por produto para instalar, baixar ou exportar o <c>configuration.xml</c>.
/// </summary>
public sealed partial class OfficeViewModel : ExtensionPageViewModelBase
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
        Products = [.. OfficeCatalog.Products.Where(p => IsSuite(p.ProductId)).Select(p => new OfficeChoice(p.ProductId, p.DisplayName))];
        _selectedProduct = Pick(Products, new OfficeSettings().Product);
        _selectedArchitecture = Architectures[0];
        _selectedChannel = Channels[0];
        _selectedLanguage = Languages[0];
        _toolUrl = _defaultToolUrl;
        _toolSha256 = _defaultToolSha256;
        CancelCommand = new RelayCommand(() => _running?.Cancel(), () => IsBusy);

        Title = "Office";
        SearchPlaceholder = "Pesquisar aplicativos do Office";
        Actions.Add(new("Cancelar", CancelCommand));
        Actions.Add(new("Baixar offline", new AsyncRelayCommand(DownloadSelectedAsync)));
        Actions.Add(new("Exportar XML", new AsyncRelayCommand(ExportSelectedAsync)));
        Actions.Add(new("Instalar seleção", new AsyncRelayCommand(() => InstallAsync(SelectedIds(), Mark)), IsPrimary: true));
        _installOne = new AsyncRelayCommand<ExtensionItemViewModel>(item =>
            item?.Source is string id ? InstallAsync([id], Mark) : Task.CompletedTask);
        PublishApps();
    }

    private readonly AsyncRelayCommand<ExtensionItemViewModel> _installOne;
    private List<ExtensionItemViewModel> _apps = [];

    /// <summary>Seletores de arquivo, ligados pela view.</summary>
    public Func<Task<string?>>? PickDownloadFolder { get; set; }

    public Func<Task<string?>>? PickExportPath { get; set; }

    public IReadOnlyList<string> SelectedIds() => [.. _apps.Where(row => row.IsSelected).Select(row => (string)row.Source!)];

    partial void OnSelectedProductChanged(OfficeChoice value) => PublishApps();

    partial void OnSelectedChannelChanged(OfficeChoice value) => PublishApps();

    private void PublishApps()
    {
        // Durante a construção ainda falta o resto do estado.
        if (_installOne is null)
            return;

        var selected = SelectedIds();
        _apps =
        [
            .. AvailableApps().Select(app =>
            {
                var product = OfficeCatalog.Products.First(p => p.ProductId == (app.ProductId ?? SelectedProduct.Value));
                return new ExtensionItemViewModel
                {
                    Source = app.Id,
                    Icon = IconRoot + "Icons/fluent/mcp/apps_20_regular.svg",
                    Title = app.Name,
                    Subtitle = product.DisplayName,
                    StatusText = app.ProductId is null ? ChannelFor(product.ProductId) : OfficeCatalog.DefaultChannel(product.ProductId),
                    ShowSelection = true,
                    IsSelected = selected.Contains(app.Id),
                    ActionLabel = "Instalar",
                    ItemActionCommand = _installOne,
                };
            }),
        ];
        SetItems(_apps);
    }

    private void Mark(string id, bool working)
    {
        foreach (var row in _apps.Where(row => (string)row.Source! == id))
            row.ShowProgress = working;
    }

    private async Task DownloadSelectedAsync()
    {
        if (SelectedIds() is { Count: > 0 } ids && PickDownloadFolder is not null && await PickDownloadFolder() is { } folder)
            await DownloadAsync(ids, folder, Mark);
    }

    private async Task ExportSelectedAsync()
    {
        if (SelectedIds() is { Count: > 0 } ids && PickExportPath is not null && await PickExportPath() is { } path)
            await ExportAsync(ids, path);
    }

    private static readonly OfficeApp[] SeparateApps =
    [
        new("Visio", "Visio Professional 2024", "VisioPro2024Volume"),
        new("Project", "Project Professional 2024", "ProjectPro2024Volume"),
    ];

    public IReadOnlyList<OfficeChoice> Products { get; }

    [ObservableProperty]
    private OfficeChoice _selectedProduct;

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

    protected override void OnBusyChanged(bool value) => CancelCommand.NotifyCanExecuteChanged();

    public void Load(OfficeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SelectedProduct = Pick(Products, settings.Product);
        SelectedArchitecture = Pick(Architectures, settings.Architecture);
        SelectedChannel = Pick(Channels, settings.Channel);
        SelectedLanguage = Pick(Languages, settings.Language);
        RemoveMsi = settings.RemoveMsi;
        UpdatesEnabled = settings.UpdatesEnabled;
        ToolUrl = settings.ToolUrl.Length > 0 ? settings.ToolUrl : _defaultToolUrl;
        ToolSha256 = settings.ToolSha256.Length > 0 ? settings.ToolSha256 : _defaultToolSha256;
    }

    public OfficeSettings ToSettings() => new()
    {
        Product = SelectedProduct.Value,
        Architecture = SelectedArchitecture.Value,
        Channel = SelectedChannel.Value,
        Language = SelectedLanguage.Value,
        RemoveMsi = RemoveMsi,
        UpdatesEnabled = UpdatesEnabled,
        // O que veio das variáveis de ambiente não é gravado: elas continuam valendo se mudarem.
        ToolUrl = ToolUrl.Trim() == _defaultToolUrl ? "" : ToolUrl.Trim(),
        ToolSha256 = ToolSha256.Trim() == _defaultToolSha256 ? "" : ToolSha256.Trim(),
    };

    /// <summary>Canal que vale para o produto: o escolhido ou, no automático, o do próprio produto.</summary>
    public string ChannelFor(string productId) =>
        SelectedChannel.Value.Length > 0 ? SelectedChannel.Value : OfficeCatalog.DefaultChannel(productId);

    /// <summary>Linhas da página: os aplicativos que o produto escolhido traz, mais Visio e Project.</summary>
    public IReadOnlyList<OfficeApp> AvailableApps() =>
    [
        .. OfficeCatalog.Apps.Where(app => Includes(SelectedProduct.Value, app))
            .Select(app => new OfficeApp(app, app is "OneDrive" or "Teams" ? $"Microsoft {app}" : app)),
        .. SeparateApps,
    ];

    /// <summary>
    /// Um plano por produto: a suíte escolhida só com os aplicativos pedidos e, à parte, Visio e Project.
    /// </summary>
    public IReadOnlyList<OfficeDeploymentPlan> BuildPlans(IReadOnlyList<string> appIds)
    {
        ArgumentNullException.ThrowIfNull(appIds);
        var plans = new List<OfficeDeploymentPlan>();
        if (appIds.Any(OfficeCatalog.Apps.Contains))
            plans.Add(Plan(SelectedProduct.Value, [.. OfficeCatalog.Apps.Where(app => !appIds.Contains(app))]));
        plans.AddRange(SeparateApps.Where(app => appIds.Contains(app.Id)).Select(app => Plan(app.ProductId!, [])));
        return plans;
    }

    /// <summary>Instala com uma única confirmação; para na primeira falha.</summary>
    public async Task InstallAsync(IReadOnlyList<string> appIds, Action<string, bool>? working = null)
    {
        var plans = BuildPlans(appIds);
        if (IsBusy || plans.Count == 0 || Tool() is not { } tool)
            return;

        var warning = appIds.Any(OfficeCatalog.Apps.Contains)
            ? $" Do {SelectedProduct.Label} entram só os aplicativos escolhidos; os outros, se já instalados, são removidos."
            : "";
        if (!await _confirmInstall(
                $"{string.Join(", ", appIds)} será instalado agora, em silêncio.{warning} Feche os programas do Office antes de continuar."))
            return;

        await RunAsync("Instalando o Office…", "Office instalado.", appIds, plans, working,
            (plan, progress, ct) => _actions.Install(tool, plan, progress, ct));
    }

    /// <summary>Gera o cache offline na pasta escolhida (compartilhável pela página LAN).</summary>
    public async Task DownloadAsync(IReadOnlyList<string> appIds, string folder, Action<string, bool>? working = null)
    {
        var plans = BuildPlans(appIds);
        if (IsBusy || plans.Count == 0 || Tool() is not { } tool)
            return;

        await RunAsync("Baixando os arquivos do Office…", $"Arquivos do Office baixados em {folder}.", appIds, plans, working,
            (plan, progress, ct) => _actions.Download(tool, plan, folder, progress, ct));
    }

    public async Task ExportAsync(IReadOnlyList<string> appIds, string path)
    {
        var plans = BuildPlans(appIds);
        if (plans.Count != 1)
        {
            StatusMessage = "O configuration.xml descreve um produto: marque só aplicativos da suíte, só Visio ou só Project.";
            return;
        }

        var xml = OfficeConfigurationBuilder.Build(plans[0]);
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

    private OfficeDeploymentPlan Plan(string productId, IReadOnlyList<string> excluded) => new(
        productId,
        [SelectedLanguage.Value],
        excluded,
        // O canal escolhido vale para a suíte; Visio e Project têm o próprio.
        IsSuite(productId) ? ChannelFor(productId) : OfficeCatalog.DefaultChannel(productId),
        SelectedArchitecture.Value,
        RemoveMsi,
        UpdatesEnabled);

    private static bool IsSuite(string productId) => SeparateApps.All(app => app.ProductId != productId);

    // O que cada suíte não traz (excluir um aplicativo ausente no XML não faz mal).
    private static bool Includes(string productId, string app) => productId switch
    {
        "HomeBusiness2024Retail" => app is not ("Access" or "Publisher" or "Teams"),
        "ProPlus2024Volume" => app != "Publisher",
        _ => true,
    };

    private static OfficeChoice Pick(IReadOnlyList<OfficeChoice> choices, string value) =>
        choices.FirstOrDefault(choice => choice.Value == value) ?? choices[0];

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
        IReadOnlyList<string> appIds,
        IReadOnlyList<OfficeDeploymentPlan> plans,
        Action<string, bool>? working,
        Func<OfficeDeploymentPlan, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> action)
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
            foreach (var id in appIds)
                working?.Invoke(id, true);
            foreach (var plan in plans)
            {
                var result = await action(plan, progress, cancellation.Token);
                if (!result.IsSuccess)
                {
                    outcome = result.Message ?? "A operação do Office falhou.";
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            outcome = "Operação cancelada.";
        }
        finally
        {
            foreach (var id in appIds)
                working?.Invoke(id, false);
            IsBusy = false;
            _running = null;
        }

        StatusMessage = outcome;
    }
}
