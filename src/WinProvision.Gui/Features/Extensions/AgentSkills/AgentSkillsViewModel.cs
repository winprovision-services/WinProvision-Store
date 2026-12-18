using WinProvision.Platform.Localization;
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
        Title = Localizer.T("Agent Skills");
        SearchPlaceholder = Localizer.T("Search skills and plugins");
        Actions.Add(new(Localizer.T("Add source"), ShowAddSourceCommand, icon: "icon:action.add"));
        Actions.Add(new(Localizer.T("Sync skills"), SyncCommand, IsPrimary: true, icon: "icon:action.refresh"));
        AddFilters(
            new(Localizer.T("Installed skills"), item => item.Source is SkillItem { IsInstalled: true }),
            new(Localizer.T("Discover"), item => item.Source is SkillItem { IsInstalled: false }),
            new(Localizer.T("Sources"), item => item.Source is SkillSourceLocator),
            new(Localizer.T("Plugins"), item => item.Source is AgentPluginItem),
            new(Localizer.T("Marketplaces"), item => item.Source is AgentPluginMarketplace),
            new("Presets", item => item.Source is SkillPreset),
            new(Localizer.T("Project"), item => item.Source is ProjectSkill));
        Tabs = [.. Filters.Take(3)];
        MenuActions.Add(new(Localizer.T("Agent plugins"), new RelayCommand(() => SelectFilter(Filters[3]))));
        MenuActions.Add(new(Localizer.T("Marketplaces"), new RelayCommand(() => SelectFilter(Filters[4]))));
        MenuActions.Add(new("Presets", new RelayCommand(() => SelectFilter(Filters[5]))));
        MenuActions.Add(new(Localizer.T("Project"), new RelayCommand(() => SelectFilter(Filters[6]))));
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

    public string Summary => string.Format(Localizer.T("{0} skill(s) installed • Destination: {1}"), Installed.Count, SkillRow.Destination);

    protected override void OnFilterChanged()
    {
        OnPropertyChanged(nameof(IsInstalledTab));
        OnPropertyChanged(nameof(IsPresetsTab));
        OnPropertyChanged(nameof(IsProjectTab));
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
        const string pluginIcon = "icon:nav.apps";
        const string marketIcon = "icon:object.globe";
        var installedIds = Installed.Select(skill => skill.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        SetItems(
        [
            .. FilterByAgent().Select(skill => Row(_updates.TryGetValue(skill.Id, out var update)
                ? skill with { HasUpdate = true, Version = update.Version, NewVersion = update.NewVersion }
                : skill)),
            .. Skills.Where(skill => !installedIds.Contains(skill.Id)).Select(Row),
            .. Sources.Select(source => new ExtensionItemViewModel
            {
                Source = source,
                Icon = marketIcon,
                Title = source.Kind == SkillSourceKind.Local ? Path.GetFileName(source.Name) : source.Name,
                Subtitle = source.Kind == SkillSourceKind.Local ? source.Name : source.Url.AbsoluteUri,
                ActionLabel = Localizer.T("Remove"),
                ItemActionCommand = _itemAction,
            }),
            .. _presets.Select(PresetRow),
            .. _projectSkills.Select(ProjectRow),
            .. Plugins.Select(plugin => new ExtensionItemViewModel
            {
                Source = plugin,
                Icon = pluginIcon,
                Title = plugin.Id,
                Subtitle = plugin.Description,
                StatusText = plugin.Status,
                StatusTone = plugin.IsInstalled ? StatusBadgeSeverity.Success : StatusBadgeSeverity.Info,
                ActionLabel = plugin.IsInstalled ? Localizer.T("Uninstall") : Localizer.T("Install"),
                ItemActionCommand = _itemAction,
            }),
            .. Marketplaces.Select(marketplace => new ExtensionItemViewModel
            {
                Source = marketplace,
                Icon = marketIcon,
                Title = marketplace.Name,
                Subtitle = marketplace.Source,
                ActionLabel = marketplace.CanManage ? Localizer.T("Remove") : "",
                ItemActionCommand = _itemAction,
            }),
        ]);
        OnPropertyChanged(nameof(Summary));
    }

    private IReadOnlyList<Devolutions.AgentSkills.AgentInfo> _agents = [];

    /// <summary>Onde a próxima instalação vai parar (aba "Descobrir").</summary>
    public ObservableCollection<AgentChip> InstallTargets { get; } = [];

    private void LoadInstallTargets()
    {
        var saved = AgentSkillsService.TargetAgents;
        InstallTargets.Clear();
        foreach (var chip in AgentChips.Build(_agents, saved.Count == 0 ? null : saved))
            InstallTargets.Add(chip with { Command = new RelayCommand(() => ToggleInstallTarget(chip)) });
    }

    private void ToggleInstallTarget(AgentChip chip)
    {
        try
        {
            AgentSkillsService.TargetAgents = AgentChips.Remember(
                [.. InstallTargets.Select(other => other.AgentIds[0] == chip.AgentIds[0] ? chip with { IsChecked = !chip.IsChecked } : other)]);
        }
        catch (IOException ex)
        {
            StatusMessage = ex.Message;
        }

        LoadInstallTargets();
    }

    /// <summary>Visão por agente (aba "Instaladas"): um botão por grupo, com a contagem.</summary>
    public ObservableCollection<AgentChip> AgentViews { get; } = [];

    public bool IsInstalledTab => FilterIndex == 0;

    private string? _agentView;

    private IEnumerable<SkillItem> FilterByAgent()
    {
        var groups = AgentChips.Build(_agents, [.. Installed.SelectMany(skill => skill.Agents ?? []).Distinct()]);
        var selected = groups.FirstOrDefault(group => group.AgentIds[0] == _agentView);
        AgentViews.Clear();
        AddView(string.Format(Localizer.T("All ({0})"), Installed.Count), null, selected is null);
        foreach (var group in groups)
        {
            var count = Installed.Count(skill => AgentChips.Sees(group, skill.Path, skill.Agents));
            AddView($"{group.Label} ({count})", group.AgentIds[0], ReferenceEquals(group, selected));
        }

        return selected is null ? Installed : Installed.Where(skill => AgentChips.Sees(selected, skill.Path, skill.Agents));
    }

    private void AddView(string label, string? id, bool isSelected) =>
        AgentViews.Add(new(label, label, [], isSelected, CanToggle: true)
        {
            Command = new RelayCommand(() =>
            {
                _agentView = id;
                Publish();
            }),
        });

    private Task AdoptAsync(SkillItem skill) => RunAsync(async (progress, token) =>
    {
        if (!await _confirm(Localizer.T("Adopt skill"),
            string.Format(Localizer.T("Move {0} to the shared folder and link it back to the agents that have it?"), skill.Id),
            Localizer.T("Adopt")))
            return;

        try
        {
            await _service.AdoptAsync(skill, progress, token);
            StatusMessage = string.Format(Localizer.T("{0} is now in the shared folder."), skill.Id);
        }
        finally
        {
            await ReloadInstalledAsync(CancellationToken.None);
        }
    });

    private IReadOnlyList<AgentChip> CardChips(SkillItem skill) =>
        !skill.IsInstalled || !AgentChips.IsInSharedFolder(skill.Path)
            ? []
            : [.. AgentChips.Build(_agents, skill.Agents ?? []).Select(chip =>
                chip with { Command = new AsyncRelayCommand(() => ToggleAgentAsync(skill, chip)) })];

    private async Task ToggleAgentAsync(SkillItem skill, AgentChip chip)
    {
        // O clique já inverteu o botão; republicar volta ao estado do disco se nada for feito.
        if (IsBusy)
        {
            Publish();
            return;
        }

        await RunAsync(async (progress, token) =>
        {
            try
            {
                await _service.SetAgentAsync(skill, chip.AgentIds[0], !chip.IsChecked, progress, token);
                StatusMessage = string.Format(Localizer.T(chip.IsChecked ? "{0} turned off for {1}." : "{0} turned on for {1}."), skill.Id, chip.Label);
            }
            finally
            {
                await ReloadInstalledAsync(CancellationToken.None);
            }
        });
    }

    private SkillRow Row(SkillItem skill) => new(skill, CardChips(skill))
    {
        AdoptCommand = new AsyncRelayCommand(() => AdoptAsync(skill)),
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
            StatusMessage = string.Format(Localizer.T("Folder of {0} not found."), skill.Id);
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
            SkillPreset preset => ApplyPresetAsync(preset),
            ProjectSkill entry => ProjectActionAsync(entry),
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
        LoadPresets();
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
        var (agents, installed) = await Task.Run(() => (_service.GetSupportedAgents(), _service.ListInstalled(token)), token);
        _agents = agents;
        LoadInstallTargets();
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

    /// <summary>Seletores da janela, ligados pela view. Null cancela.</summary>
    public Func<Task<string?>>? PickSourceFolder { get; set; }

    public Func<Task<string?>>? PickSourceArchive { get; set; }

    [RelayCommand]
    private Task AddFolderSourceAsync() => AddPickedAsync(PickSourceFolder);

    [RelayCommand]
    private Task AddArchiveSourceAsync() => AddPickedAsync(PickSourceArchive);

    private async Task AddPickedAsync(Func<Task<string?>>? pick)
    {
        if (IsBusy || pick is null || await pick() is not { } path)
            return;

        SourceInput = path;
        await AddSourceAsync();
    }

    [RelayCommand]
    private Task AddSourceAsync() => RunAsync(async (progress, token) =>
    {
        var result = await _service.AddSourceAsync(SourceInput, progress, token);
        Skills.Clear();
        LoadSources();
        SourceInput = "";
        StatusMessage = result.Added ? string.Format(Localizer.T("Source {0} added."), result.Source.Name) : string.Format(Localizer.T("{0} was already in the list."), result.Source.Name);
    });

    private async Task RemoveSource(SkillSourceLocator source)
    {
        if (IsBusy || !await _confirm(Localizer.T("Remove source"), $"Remover a fonte {source.Name}? As skills instaladas continuam.", Localizer.T("Remove")))
            return;

        _service.RemoveSource(source);
        Skills.Clear();
        LoadSources();
        StatusMessage = string.Format(Localizer.T("Source {0} removed."), source.Name);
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
        StatusMessage = string.Format(Localizer.T("{0} skill(s) found."), Skills.Count);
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
        StatusMessage = updates.Count == 0 ? Localizer.T("No updates found.") : $"{updates.Count} atualização(ões) disponível(is).";
    });

    [RelayCommand]
    private Task PreviewSkillAsync() => RunAsync(async (_, token) =>
    {
        if (SelectedSkill is not { } skill)
            return;

        var preview = await _service.PreviewAsync(skill, token);
        Preview = Warnings(preview) + preview.Markdown;
        StatusMessage = string.Format(Localizer.T("{0} file(s) in {1}."), preview.Files.Count, skill.Name);
    });

    private static string Warnings(Devolutions.AgentSkills.SkillPreview preview)
    {
        List<string> warnings = [];
        if (preview.ContainsScripts || preview.ContainsExecutables)
            warnings.Add(Localizer.T("WARNING: contains scripts or executables."));
        if (preview.AllowedTools.Count > 0)
            warnings.Add(Localizer.T("Requests access to tools: ") + string.Join(", ", preview.AllowedTools));
        return warnings.Count == 0 ? "" : string.Join('\n', warnings) + "\n\n";
    }

    [RelayCommand]
    private Task InstallAsync() => RunAsync(async (progress, token) =>
    {
        if (SelectedSkill is not { IsInstalled: false } skill)
        {
            StatusMessage = Localizer.T("Select a skill that is not installed yet.");
            return;
        }

        var warnings = Warnings(await _service.PreviewAsync(skill, token));
        if (!await _confirm(Localizer.T("Install skill"),
            $"{warnings}Instalar {skill.Name} de {skill.SourceName} nos agentes escolhidos? Ela passa a instruir esses agentes.", Localizer.T("Install")))
            return;

        await _service.PerformAsync(skill, SkillAction.Install, progress, token);
        await ReloadInstalledAsync(token);
        StatusMessage = string.Format(Localizer.T("{0} installed."), skill.Name);
    });

    [RelayCommand]
    private Task UpdateSkillAsync() => RunAsync(async (progress, token) =>
    {
        if (SelectedSkill is not { IsInstalled: true } skill)
        {
            StatusMessage = Localizer.T("Select an installed skill.");
            return;
        }

        await _service.PerformAsync(skill, SkillAction.Update, progress, token);
        _updates.Remove(skill.Id);
        await ReloadInstalledAsync(token);
        StatusMessage = string.Format(Localizer.T("{0} updated."), skill.Name);
    });

    [RelayCommand]
    private Task RemoveSkillAsync() => RunAsync(async (progress, token) =>
    {
        if (SelectedSkill is not { IsInstalled: true } skill
            || !await _confirm(Localizer.T("Remove skill"), $"Remover {skill.Name} de todos os agentes?", Localizer.T("Remove")))
            return;

        await _service.PerformAsync(skill, SkillAction.Remove, progress, token);
        _updates.Remove(skill.Id);
        await ReloadInstalledAsync(token);
        StatusMessage = string.Format(Localizer.T("{0} removed."), skill.Name);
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
            AgentPluginAction.Install => ($"Instalar {plugin.Id} no {provider.Name}?", Localizer.T("Install")),
            AgentPluginAction.Uninstall => ($"Desinstalar {plugin.Id}? {provider.RemovalWarning}", Localizer.T("Uninstall")),
            _ => ((string, string)?)null,
        };
        if (question is var (message, button) && !await _confirm(Localizer.T("Plugin"), message, button))
            return;

        var output = await provider.PerformAsync(plugin.Id, action, token);
        await ReloadPluginsAsync(provider, token);
        StatusMessage = string.IsNullOrWhiteSpace(output) ? provider.RestartNotice : output;
    });

    [RelayCommand]
    private Task AddMarketplaceAsync() => RunAsync(async (_, token) =>
    {
        if (Provider is not { } provider || string.IsNullOrWhiteSpace(MarketplaceInput)
            || !await _confirm(Localizer.T("Marketplace"), $"Adicionar o marketplace {MarketplaceInput.Trim()} ao {provider.Name}?", "Adicionar"))
            return;

        StatusMessage = await provider.AddMarketplaceAsync(MarketplaceInput.Trim(), token);
        MarketplaceInput = "";
        await ReloadPluginsAsync(provider, token);
    });

    [RelayCommand]
    private Task RemoveMarketplaceAsync() => RunAsync(async (_, token) =>
    {
        if (Provider is not { } provider || SelectedMarketplace is not { CanManage: true } marketplace
            || !await _confirm(Localizer.T("Marketplace"), $"Remover {marketplace.Name}? {provider.RemovalWarning}", Localizer.T("Remove")))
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
        StatusMessage = Localizer.T("Working…");
        try
        {
            await work(new Progress<string>(message =>
            {
                if (IsBusy)
                    StatusMessage = message;
            }), operation.Token);
            if (StatusMessage == Localizer.T("Working…"))
                StatusMessage = "";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = Localizer.T("Operation cancelled.");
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
