using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Extensions.AgentSkills;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

/// <summary>
/// Página Agent Skills: skills (fontes, descobrir, instalar, atualizar, remover) e plugins dos agentes.
/// Nada é consultado até o usuário pedir, e toda instalação ou remoção é confirmada.
/// </summary>
public sealed partial class AgentSkillsViewModel : ExtensionPageViewModelBase
{
    private readonly AgentSkillsService _service;
    private readonly Func<string, string, string, Task<bool>> _confirm;
    private CancellationTokenSource? _operation;

    public AgentSkillsViewModel(
        AgentSkillsService service,
        IReadOnlyList<IAgentPluginService> providers,
        Func<string, string, string, Task<bool>> confirm)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        Providers = providers ?? throw new ArgumentNullException(nameof(providers));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        _provider = providers.Count > 0 ? providers[0] : null;
        Title = "Agent Skills";
        SearchPlaceholder = "Pesquisar skills e plugins";
        const string symbols = IconRoot + "Symbols/";
        Actions.Add(new("Adicionar fonte", ShowAddSourceCommand, icon: symbols + "add_20_regular.svg"));
        Actions.Add(new("Sincronizar skills", SyncCommand, IsPrimary: true, icon: symbols + "arrow_sync_20_regular.svg"));
        AddFilters(
            new("Instaladas", item => item.Source is SkillItem { IsInstalled: true }),
            new("Descobrir", item => item.Source is SkillItem { IsInstalled: false }),
            new("Fontes", item => item.Source is SkillSourceLocator),
            new("Plugins", item => item.Source is AgentPluginItem),
            new("Marketplaces", item => item.Source is AgentPluginMarketplace));
        Tabs = [.. Filters.Take(3)];
        MenuActions.Add(new("Plugins dos agentes", new RelayCommand(() => SelectFilter(Filters[3]))));
        MenuActions.Add(new("Marketplaces", new RelayCommand(() => SelectFilter(Filters[4]))));
        _itemAction = new AsyncRelayCommand<ExtensionItemViewModel>(ItemActionAsync);
    }

    private readonly AsyncRelayCommand<ExtensionItemViewModel> _itemAction;

    /// <summary>As três pílulas visíveis; plugins e marketplaces ficam na engrenagem.</summary>
    public IReadOnlyList<ExtensionFilterTab> Tabs { get; }

    public bool IsDiscoverTab => FilterIndex == 1;

    public bool IsSourcesTab => FilterIndex == 2;

    public bool IsPluginsTab => FilterIndex == 3;

    public bool IsMarketplacesTab => FilterIndex == 4;

    public bool IsProviderTab => IsPluginsTab || IsMarketplacesTab;

    public string Summary => $"{Installed.Count} {(Installed.Count == 1 ? "skill instalada" : "skills instaladas")} • Destino: {SkillRow.Destination}";

    protected override void OnFilterChanged()
    {
        OnPropertyChanged(nameof(IsDiscoverTab));
        OnPropertyChanged(nameof(IsSourcesTab));
        OnPropertyChanged(nameof(IsPluginsTab));
        OnPropertyChanged(nameof(IsMarketplacesTab));
        OnPropertyChanged(nameof(IsProviderTab));
        // Abrir "Descobrir" pela primeira vez já busca nas fontes.
        if (IsDiscoverTab && Skills.Count == 0 && Sources.Count > 0 && !IsBusy)
            DiscoverCommand.Execute(null);
    }

    protected override void OnCurrentSelected(ExtensionItemViewModel item)
    {
        switch (item.Source)
        {
            case SkillItem skill:
                SelectedSkill = skill;
                break;
            case AgentPluginItem plugin:
                SelectedPlugin = plugin;
                break;
            case AgentPluginMarketplace marketplace:
                SelectedMarketplace = marketplace;
                break;
        }
    }

    private void Publish()
    {
        const string pluginIcon = IconRoot + "Icons/fluent/mcp/apps_20_regular.svg";
        const string marketIcon = IconRoot + "Icons/fluent/mcp/globe_20_regular.svg";
        var installedIds = Installed.Select(skill => skill.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        SetItems(
        [
            .. Installed.Select(skill => Row(_updates.TryGetValue(skill.Id, out var update)
                ? skill with { HasUpdate = true, Version = update.Version, NewVersion = update.NewVersion }
                : skill)),
            .. Skills.Where(skill => !installedIds.Contains(skill.Id)).Select(Row),
            .. Sources.Select(source => new ExtensionItemViewModel
            {
                Source = source,
                Icon = marketIcon,
                Title = source.Name,
                Subtitle = source.Url.AbsoluteUri,
                ActionLabel = "Remover",
                ItemActionCommand = _itemAction,
            }),
            .. Plugins.Select(plugin => new ExtensionItemViewModel
            {
                Source = plugin,
                Icon = pluginIcon,
                Title = plugin.Id,
                Subtitle = plugin.Description,
                StatusText = plugin.Status,
                StatusTone = plugin.IsInstalled ? StatusBadgeSeverity.Success : StatusBadgeSeverity.Info,
                ActionLabel = plugin.IsInstalled ? "Desinstalar" : "Instalar",
                ItemActionCommand = _itemAction,
            }),
            .. Marketplaces.Select(marketplace => new ExtensionItemViewModel
            {
                Source = marketplace,
                Icon = marketIcon,
                Title = marketplace.Name,
                Subtitle = marketplace.Source,
                ActionLabel = marketplace.CanManage ? "Remover" : "",
                ItemActionCommand = _itemAction,
            }),
        ]);
        OnPropertyChanged(nameof(Summary));
    }

    private SkillRow Row(SkillItem skill) => new(skill)
    {
        ItemActionCommand = _itemAction,
        OpenFolderCommand = new RelayCommand(() => OpenFolder(skill)),
        RemoveCommand = new AsyncRelayCommand(() =>
        {
            SelectedSkill = skill;
            return RemoveSkillAsync();
        }),
    };

    private void OpenFolder(SkillItem skill)
    {
        if (skill.Path is { } path && Directory.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        else
            StatusMessage = $"Pasta de {skill.Id} não encontrada.";
    }

    private Task ItemActionAsync(ExtensionItemViewModel? item)
    {
        if (item is null)
            return Task.CompletedTask;

        OnCurrentSelected(item);
        return item.Source switch
        {
            SkillItem { HasUpdate: true } => UpdateSkillAsync(),
            SkillItem { IsInstalled: true } => RemoveSkillAsync(),
            SkillItem => InstallAsync(),
            AgentPluginItem plugin => PluginActionAsync(plugin.IsInstalled ? "Uninstall" : "Install"),
            SkillSourceLocator source => RemoveSource(source),
            _ => RemoveMarketplaceAsync(),
        };
    }

    private readonly Dictionary<string, SkillItem> _updates = new(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<SkillItem> Installed { get; } = [];

    /// <summary>Resultado da última busca em "Descobrir".</summary>
    public ObservableCollection<SkillItem> Skills { get; } = [];

    public ObservableCollection<SkillSourceLocator> Sources { get; } = [];

    public IReadOnlyList<IAgentPluginService> Providers { get; }

    public ObservableCollection<AgentPluginItem> Plugins { get; } = [];

    public ObservableCollection<AgentPluginMarketplace> Marketplaces { get; } = [];

    [ObservableProperty] private SkillItem? _selectedSkill;
    [ObservableProperty] private SkillSourceLocator? _selectedSource;
    [ObservableProperty] private string _sourceInput = "";
    [ObservableProperty] private string _query = "";
    [ObservableProperty] private string _preview = "";
    [ObservableProperty] private IAgentPluginService? _provider;
    [ObservableProperty] private AgentPluginItem? _selectedPlugin;
    [ObservableProperty] private AgentPluginMarketplace? _selectedMarketplace;
    [ObservableProperty] private string _marketplaceInput = "";

    public bool PublicCatalog
    {
        get => _service.SkillsShDiscoveryEnabled;
        set
        {
            try
            {
                _service.SkillsShDiscoveryEnabled = value;
            }
            catch (IOException ex)
            {
                StatusMessage = ex.Message;
            }

            OnPropertyChanged();
        }
    }

    /// <summary>Lê só o que está no disco: fontes e skills instaladas. Nada vai à rede.</summary>
    public Task LoadAsync() => RunAsync(async (_, token) =>
    {
        LoadSources();
        await ReloadInstalledAsync(token);
    });

    private void LoadSources()
    {
        Sources.Clear();
        foreach (var source in AgentSkillsService.GetConfiguredSources())
            Sources.Add(source);
        Publish();
    }

    private async Task ReloadInstalledAsync(CancellationToken token)
    {
        var installed = await Task.Run(() => _service.ListInstalled(token), token);
        Installed.Clear();
        foreach (var skill in installed.OrderBy(skill => skill.Id, StringComparer.OrdinalIgnoreCase))
            Installed.Add(skill with { IsInstalled = true });
        Publish();
    }

    partial void OnSelectedSkillChanged(SkillItem? value) => Preview = "";

    partial void OnProviderChanged(IAgentPluginService? value)
    {
        Plugins.Clear();
        Marketplaces.Clear();
        Publish();
    }

    [RelayCommand]
    private void Cancel() => _operation?.Cancel();

    [RelayCommand]
    private void ShowAddSource() => SelectFilter(Filters[2]);

    [RelayCommand]
    private Task AddSourceAsync() => RunAsync(async (progress, token) =>
    {
        var result = await _service.AddSourceAsync(SourceInput, progress, token);
        Skills.Clear();
        LoadSources();
        SourceInput = "";
        StatusMessage = result.Added ? $"Fonte {result.Source.Name} adicionada." : $"{result.Source.Name} já estava na lista.";
    });

    private async Task RemoveSource(SkillSourceLocator source)
    {
        if (IsBusy || !await _confirm("Remover fonte", $"Remover a fonte {source.Name}? As skills instaladas continuam.", "Remover"))
            return;

        _service.RemoveSource(source);
        Skills.Clear();
        LoadSources();
        StatusMessage = $"Fonte {source.Name} removida.";
    }

    [RelayCommand]
    private Task DiscoverAsync() => RunAsync(async (progress, token) =>
    {
        var found = await Task.Run(() => _service.Search(Query.Trim(), progress, token, filterSources: Query.Trim().Length > 0), token);
        SelectedSkill = null;
        Skills.Clear();
        foreach (var item in found.OrderBy(item => item.Id, StringComparer.OrdinalIgnoreCase))
            Skills.Add(item);
        Publish();
        StatusMessage = $"{Skills.Count} skill(s) encontrada(s).";
    });

    /// <summary>Relê as instaladas e procura atualizações nas fontes.</summary>
    [RelayCommand]
    private Task SyncAsync() => RunAsync(async (progress, token) =>
    {
        SelectFilter(Filters[0]);
        await ReloadInstalledAsync(token);
        var updates = await Task.Run(() => _service.CheckUpdates(progress, token), token);
        _updates.Clear();
        foreach (var update in updates)
            _updates[update.Id] = update;
        Publish();
        StatusMessage = updates.Count == 0 ? "Nenhuma atualização encontrada." : $"{updates.Count} atualização(ões) disponível(is).";
    });

    [RelayCommand]
    private Task PreviewSkillAsync() => RunAsync(async (_, token) =>
    {
        if (SelectedSkill is not { } skill)
            return;

        var preview = await _service.PreviewAsync(skill, token);
        Preview = Warnings(preview) + preview.Markdown;
        StatusMessage = $"{preview.Files.Count} arquivo(s) em {skill.Name}.";
    });

    private static string Warnings(Devolutions.AgentSkills.SkillPreview preview)
    {
        List<string> warnings = [];
        if (preview.ContainsScripts || preview.ContainsExecutables)
            warnings.Add("ATENÇÃO: contém scripts ou executáveis.");
        if (preview.AllowedTools.Count > 0)
            warnings.Add("Pede acesso às ferramentas: " + string.Join(", ", preview.AllowedTools));
        return warnings.Count == 0 ? "" : string.Join('\n', warnings) + "\n\n";
    }

    [RelayCommand]
    private Task InstallAsync() => RunAsync(async (progress, token) =>
    {
        if (SelectedSkill is not { IsInstalled: false } skill)
        {
            StatusMessage = "Selecione uma skill ainda não instalada.";
            return;
        }

        var warnings = Warnings(await _service.PreviewAsync(skill, token));
        if (!await _confirm("Instalar skill",
            $"{warnings}Instalar {skill.Name} de {skill.SourceName} nos agentes detectados? Ela passa a instruir esses agentes.", "Instalar"))
            return;

        await _service.PerformAsync(skill, SkillAction.Install, progress, token);
        await ReloadInstalledAsync(token);
        StatusMessage = $"{skill.Name} instalada.";
    });

    [RelayCommand]
    private Task UpdateSkillAsync() => RunAsync(async (progress, token) =>
    {
        if (SelectedSkill is not { IsInstalled: true } skill)
        {
            StatusMessage = "Selecione uma skill instalada.";
            return;
        }

        await _service.PerformAsync(skill, SkillAction.Update, progress, token);
        _updates.Remove(skill.Id);
        await ReloadInstalledAsync(token);
        StatusMessage = $"{skill.Name} atualizada.";
    });

    [RelayCommand]
    private Task RemoveSkillAsync() => RunAsync(async (progress, token) =>
    {
        if (SelectedSkill is not { IsInstalled: true } skill
            || !await _confirm("Remover skill", $"Remover {skill.Name} de todos os agentes?", "Remover"))
            return;

        await _service.PerformAsync(skill, SkillAction.Remove, progress, token);
        _updates.Remove(skill.Id);
        await ReloadInstalledAsync(token);
        StatusMessage = $"{skill.Name} removida.";
    });

    [RelayCommand]
    private Task LoadPluginsAsync() => RunAsync(async (_, token) =>
    {
        if (Provider is not { } provider)
            return;

        await ReloadPluginsAsync(provider, token);
        StatusMessage = $"{Plugins.Count} plugin(s), {Marketplaces.Count} marketplace(s). {provider.Guidance}";
    });

    private async Task ReloadPluginsAsync(IAgentPluginService provider, CancellationToken token)
    {
        var catalog = await provider.GetCatalogAsync(token);
        if (Provider != provider)
            return;

        Plugins.Clear();
        foreach (var plugin in catalog.Plugins.OrderByDescending(plugin => plugin.IsInstalled).ThenBy(plugin => plugin.Id, StringComparer.Ordinal))
            Plugins.Add(plugin);
        Marketplaces.Clear();
        foreach (var marketplace in catalog.Marketplaces)
            Marketplaces.Add(marketplace);
        Publish();
    }

    [RelayCommand]
    private Task PluginActionAsync(string name) => RunAsync(async (_, token) =>
    {
        if (Provider is not { } provider || SelectedPlugin is not { } plugin || !Enum.TryParse<AgentPluginAction>(name, out var action))
            return;

        if (action == AgentPluginAction.Enable && plugin.Enabled)
            action = AgentPluginAction.Disable;

        var question = action switch
        {
            AgentPluginAction.Install => ($"Instalar {plugin.Id} no {provider.Name}?", "Instalar"),
            AgentPluginAction.Uninstall => ($"Desinstalar {plugin.Id}? {provider.RemovalWarning}", "Desinstalar"),
            _ => ((string, string)?)null,
        };
        if (question is var (message, button) && !await _confirm("Plugin", message, button))
            return;

        var output = await provider.PerformAsync(plugin.Id, action, token);
        await ReloadPluginsAsync(provider, token);
        StatusMessage = string.IsNullOrWhiteSpace(output) ? provider.RestartNotice : output;
    });

    [RelayCommand]
    private Task AddMarketplaceAsync() => RunAsync(async (_, token) =>
    {
        if (Provider is not { } provider || string.IsNullOrWhiteSpace(MarketplaceInput)
            || !await _confirm("Marketplace", $"Adicionar o marketplace {MarketplaceInput.Trim()} ao {provider.Name}?", "Adicionar"))
            return;

        StatusMessage = await provider.AddMarketplaceAsync(MarketplaceInput.Trim(), token);
        MarketplaceInput = "";
        await ReloadPluginsAsync(provider, token);
    });

    [RelayCommand]
    private Task RemoveMarketplaceAsync() => RunAsync(async (_, token) =>
    {
        if (Provider is not { } provider || SelectedMarketplace is not { CanManage: true } marketplace
            || !await _confirm("Marketplace", $"Remover {marketplace.Name}? {provider.RemovalWarning}", "Remover"))
            return;

        StatusMessage = await provider.RemoveMarketplaceAsync(marketplace.Name, token);
        await ReloadPluginsAsync(provider, token);
    });

    private async Task RunAsync(Func<IProgress<string>, CancellationToken, Task> work)
    {
        if (IsBusy)
            return;

        using var operation = new CancellationTokenSource();
        _operation = operation;
        IsBusy = true;
        StatusMessage = "Trabalhando…";
        try
        {
            await work(new Progress<string>(message =>
            {
                if (IsBusy)
                    StatusMessage = message;
            }), operation.Token);
            if (StatusMessage == "Trabalhando…")
                StatusMessage = "";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Operação cancelada.";
        }
        catch (Exception ex)
        {
            // Rede, git, CLI do agente ausente: vira mensagem, nunca derruba a janela.
            StatusMessage = ex.Message;
        }
        finally
        {
            _operation = null;
            IsBusy = false;
        }
    }
}
