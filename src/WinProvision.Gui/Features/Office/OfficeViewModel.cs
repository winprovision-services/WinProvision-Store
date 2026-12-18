using WinProvision.Platform.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Models;
using Avalonia.Media.Imaging;
using WinProvision.Providers.Provisioning.Office;

namespace WinProvision.Gui.Features.Office;

/// <summary>Item de lista suspensa: o valor enviado ao ODT e o texto mostrado.</summary>
public sealed record OfficeChoice(string Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Aplicativo mostrado como linha. <see cref="ProductId"/> preenchido = produto à parte (Visio, Project).</summary>
public sealed record OfficeApp(string Id, string Name, string? ProductId = null);

/// <summary>As ações do motor que alteram o disco ou o sistema e a leitura do que já está instalado.</summary>
public sealed record OfficeActions(
    Func<OfficeDeploymentToolSource, OfficeDeploymentPlan, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> Install,
    Func<OfficeDeploymentToolSource, OfficeDeploymentPlan, string, IProgress<OperationProgress>, CancellationToken, Task<OperationResult>> Download,
    Func<OfficeInstallation?>? Detect = null);

/// <summary>Linha de aplicativo: ícone do CDN ou, sem ele, a letra sobre as cores do aplicativo.</summary>
public sealed partial class OfficeRow : ExtensionItemViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoImage))]
    private Bitmap? _image;

    public bool HasNoImage => Image is null;

    public required string Letter { get; init; }

    public required string LightColor { get; init; }

    public required string DarkColor { get; init; }
}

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
        SearchPlaceholder = Localizer.T("Search Office apps");
        _cancel = new("Cancelar", CancelCommand) { IsVisible = false };
        _install = new(Localizer.T("Install selected items (0)"), new AsyncRelayCommand(() => InstallAsync(SelectedIds(), Mark)),
            IsPrimary: true, icon: "icon:action.download");
        Actions.Add(_cancel);
        Actions.Add(new("Exportar XML", new AsyncRelayCommand(ExportSelectedAsync)));
        Actions.Add(new(Localizer.T("Download offline"), new AsyncRelayCommand(DownloadSelectedAsync)));
        Actions.Add(_install);
        // Só a primeira aba lista cartões; as outras mostram o próprio painel.
        AddFilters(new(Localizer.T("Apps")), new(Localizer.T("ODT configuration"), _ => false), new(Localizer.T("On this computer"), _ => false));
        EditOptionsCommand = new RelayCommand(() => OpenSettings?.Invoke());
        RefreshCommand = new RelayCommand(Refresh);
        _ready = true;
        PublishApps();
    }

    private readonly ExtensionAction _cancel;
    private readonly ExtensionAction _install;
    private readonly bool _ready;
    private List<OfficeRow> _apps = [];
    private OfficeInstallation? _installed;

    /// <summary>Seletores de arquivo, ligados pela view.</summary>
    public Func<Task<string?>>? PickDownloadFolder { get; set; }

    public Func<Task<string?>>? PickExportPath { get; set; }

    public IRelayCommand EditOptionsCommand { get; }

    public IRelayCommand RefreshCommand { get; }

    public bool IsConfigurationTab => FilterIndex == 1;

    public bool IsComputerTab => FilterIndex == 2;

    /// <summary>Linha de resumo: produto, canal, arquitetura e idioma escolhidos.</summary>
    public string Summary => string.Join(" • ",
        ProductName(SelectedProduct.Value),
        ChannelName(ChannelFor(SelectedProduct.Value)),
        $"{SelectedArchitecture.Value} bits",
        LanguageName(SelectedLanguage.Value));

    /// <summary>O <c>configuration.xml</c> de cada produto marcado.</summary>
    public string ConfigurationXml
    {
        get
        {
            var plans = BuildPlans(SelectedIds());
            return plans.Count == 0
                ? Localizer.T("Select at least one app to see the configuration.xml.")
                : string.Join(Environment.NewLine + Environment.NewLine,
                    plans.Select(plan => OfficeConfigurationBuilder.Build(plan) is var xml && xml.IsSuccess
                        ? xml.Value
                        : xml.Message));
        }
    }

    public string ComputerDetails => _installed is not { } office
        ? Localizer.T("No Office Click-to-Run was found on this computer.")
        : string.Join(Environment.NewLine,
            string.Format(Localizer.T("Products: {0}"), string.Join(", ", office.ProductIds.Select(ProductName))),
            string.Format(Localizer.T("Version: {0}"), office.Version),
            string.Format(Localizer.T("Channel: {0}"), office.Channel.Length > 0 ? ChannelName(office.Channel) : Localizer.T("unidentified")),
            string.Format(Localizer.T("Architecture: {0} bits"), office.Architecture),
            string.Format(Localizer.T("Language: {0}"), LanguageName(office.Language)));

    /// <summary>Lê o Office instalado e marca o que já está nele, para uma instalação não removê-lo.</summary>
    public void Refresh()
    {
        var first = _installed is null;
        _installed = _actions.Detect?.Invoke();

        // Produto ainda no padrão de fábrica: passa a ser o que a máquina já tem.
        if (first && SelectedProduct.Value == new OfficeSettings().Product
            && _installed?.SuiteProductIds.FirstOrDefault(id => Products.Any(p => p.Value == id)) is { } product)
            SelectedProduct = Pick(Products, product);

        PublishApps();
        if (first && _installed is not null)
        {
            foreach (var row in _apps.Where(row => _installed.HasApp((string)row.Source!)))
                row.IsSelected = true;
        }

        OnPropertyChanged(nameof(ComputerDetails));
    }

    public IReadOnlyList<string> SelectedIds() => [.. _apps.Where(row => row.IsSelected).Select(row => (string)row.Source!)];

    protected override void OnFilterChanged()
    {
        OnPropertyChanged(nameof(IsConfigurationTab));
        OnPropertyChanged(nameof(IsComputerTab));
    }

    partial void OnSelectedProductChanged(OfficeChoice value) => PublishApps();

    partial void OnSelectedChannelChanged(OfficeChoice value) => PublishApps();

    partial void OnSelectedArchitectureChanged(OfficeChoice value) => SelectionChanged();

    partial void OnSelectedLanguageChanged(OfficeChoice value) => SelectionChanged();

    partial void OnRemoveMsiChanged(bool value) => SelectionChanged();

    partial void OnUpdatesEnabledChanged(bool value) => SelectionChanged();

    private void PublishApps()
    {
        // Durante a construção ainda falta o resto do estado.
        if (!_ready)
            return;

        var selected = SelectedIds();
        _apps =
        [
            .. AvailableApps().Select(app =>
            {
                var (letter, light, dark) = IconFor(app.Id);
                var row = new OfficeRow
                {
                    Source = app.Id,
                    Title = app.Name,
                    Letter = letter,
                    LightColor = light,
                    DarkColor = dark,
                    ShowSelection = true,
                    IsSelected = selected.Contains(app.Id),
                };
                Describe(row, app);
                _ = LoadIconAsync(row, app.Id);
                row.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName != nameof(ExtensionItemViewModel.IsSelected))
                        return;
                    Describe(row, app);
                    SelectionChanged();
                };
                return row;
            }),
        ];
        SetItems(_apps);
        SelectionChanged();
    }

    /// <summary>Arquivo do aplicativo no CDN; nulo quando não há (OneDrive).</summary>
    public static string? IconFile(string app) => app switch
    {
        "Word" or "Excel" or "PowerPoint" or "Outlook" or "OneNote" or "Access" or "Teams" =>
            $"office/media/{app.ToLowerInvariant()}.png",
        "Publisher" or "Visio" or "Project" => $"office/media/{app.ToLowerInvariant()}-normalized.png",
        _ => null,
    };

    private static async Task LoadIconAsync(OfficeRow row, string app)
    {
        if (PackageIcons.Current is { } icons && IconFile(app) is { } file)
            row.Image = await icons.LoadFileAsync(file);
    }

    private void Describe(OfficeRow row, OfficeApp app)
    {
        var installed = _installed?.HasApp(app.Id) == true;
        row.Subtitle = app.ProductId is { } own
            ? OfficeCatalog.DefaultChannel(own) + "  •  " + Localizer.T("Optional")
            : $"{ProductName(SelectedProduct.Value)}  •  {ChannelName(ChannelFor(SelectedProduct.Value))}";
        if (installed && _installed!.Version.Length > 0)
            row.Subtitle += $"  •  v{_installed.Version}";
        row.StatusText = installed ? Localizer.T("Installed") : row.IsSelected ? Localizer.T("Selected") : Localizer.T("Not installed");
        row.StatusTone = installed ? StatusBadgeSeverity.Success : StatusBadgeSeverity.Info;
        row.IsNotChosen = !installed && !row.IsSelected;
    }

    private void SelectionChanged()
    {
        if (!_ready)
            return;

        _install.Label = string.Format(Localizer.T("Install selected items ({0})"), SelectedIds().Count);
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(ConfigurationXml));
    }

    private static string ProductName(string productId) => productId switch
    {
        "O365ProPlusRetail" => "Microsoft 365",
        "ProPlus2024Volume" => "Office LTSC 2024",
        "ProPlus2021Volume" => "Office LTSC 2021",
        _ => OfficeCatalog.Products.FirstOrDefault(p => p.ProductId == productId)?.DisplayName ?? productId,
    };

    private string ChannelName(string channel) =>
        Channels.FirstOrDefault(choice => choice.Value == channel)?.Label ?? channel;

    private static string LanguageName(string language) => language.ToLowerInvariant() switch
    {
        "pt-br" => Localizer.T("Portuguese (BR)"),
        "en-us" => Localizer.T("English (US)"),
        "matchos" => Localizer.T("Windows language"),
        _ => language,
    };

    private static (string Letter, string Light, string Dark) IconFor(string app) => app switch
    {
        "Word" => ("W", "#41A5EE", "#185ABD"),
        "Excel" => ("X", "#33C481", "#107C41"),
        "PowerPoint" => ("P", "#FF8F6B", "#C43E1C"),
        "Outlook" => ("O", "#50D9FF", "#0F6CBD"),
        "OneNote" => ("N", "#CA64EA", "#7719AA"),
        "Access" => ("A", "#D86E6E", "#A4373A"),
        "Publisher" => ("P", "#33B9A5", "#077568"),
        "Teams" => ("T", "#7B83EB", "#4B53BC"),
        "OneDrive" => ("D", "#28A8EA", "#0364B8"),
        "Visio" => ("V", "#6C9BE0", "#3955A3"),
        _ => ("P", "#33C481", "#107C41"),
    };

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
        new("", Localizer.T("Automatic (per product)")),
        new("Current", Localizer.T("Current channel")),
        new("MonthlyEnterprise", Localizer.T("Monthly Enterprise channel")),
        new("SemiAnnual", Localizer.T("Semi-Annual Enterprise channel")),
        new("PerpetualVL2024", "LTSC 2024"),
        new("PerpetualVL2021", "LTSC 2021"),
    ];

    public IReadOnlyList<OfficeChoice> Languages { get; } =
        [new("pt-br", Localizer.T("Portuguese (Brazil)")), new("en-us", Localizer.T("English (United States)")), new("MatchOS", Localizer.T("Same as Windows"))];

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

    protected override void OnBusyChanged(bool value)
    {
        _cancel.IsVisible = value;
        CancelCommand.NotifyCanExecuteChanged();
    }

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
            ? " " + string.Format(Localizer.T("For {0} only the chosen apps are installed; the others, if already installed, are removed."), SelectedProduct.Label)
            : "";
        if (!await _confirmInstall(
                string.Format(Localizer.T("{0} will be installed now, silently.{1} Close the Office programs before continuing."), string.Join(", ", appIds), warning)))
            return;

        await RunAsync(Localizer.T("Installing Office…"), Localizer.T("Office installed."), appIds, plans, working,
            (plan, progress, ct) => _actions.Install(tool, plan, progress, ct));
    }

    /// <summary>Gera o cache offline na pasta escolhida (compartilhável pela página LAN).</summary>
    public async Task DownloadAsync(IReadOnlyList<string> appIds, string folder, Action<string, bool>? working = null)
    {
        var plans = BuildPlans(appIds);
        if (IsBusy || plans.Count == 0 || Tool() is not { } tool)
            return;

        await RunAsync(Localizer.T("Downloading Office files…"), string.Format(Localizer.T("Office files downloaded to {0}."), folder), appIds, plans, working,
            (plan, progress, ct) => _actions.Download(tool, plan, folder, progress, ct));
    }

    public async Task ExportAsync(IReadOnlyList<string> appIds, string path)
    {
        var plans = BuildPlans(appIds);
        if (plans.Count != 1)
        {
            StatusMessage = Localizer.T("The configuration.xml describes one product: select only suite apps, only Visio or only Project.");
            return;
        }

        var xml = OfficeConfigurationBuilder.Build(plans[0]);
        if (!xml.IsSuccess || xml.Value is null)
        {
            StatusMessage = xml.Message ?? Localizer.T("Invalid Office configuration.");
            return;
        }

        try
        {
            await File.WriteAllTextAsync(path, xml.Value);
            StatusMessage = string.Format(Localizer.T("Configuration saved to {0}."), path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = string.Format(Localizer.T("Could not write the file: {0}"), ex.Message);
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

        StatusMessage = Localizer.T("In Installation options, enter the HTTPS address and the SHA-256 of the Office Deployment Tool.");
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
                    outcome = result.Message ?? Localizer.T("The Office operation failed.");
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            outcome = Localizer.T("Operation canceled.");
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
