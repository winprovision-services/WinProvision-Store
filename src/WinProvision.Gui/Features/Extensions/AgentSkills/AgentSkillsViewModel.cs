using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Extensions.AgentSkills;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

/// <summary>
/// Página Agent Skills: skills (fontes, descobrir, instalar, atualizar, remover) e plugins dos agentes.
/// Nada é consultado até o usuário pedir, e toda instalação ou remoção é confirmada.
/// </summary>
public sealed partial class AgentSkillsViewModel : ObservableObject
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
    }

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
    [ObservableProperty] private string _statusMessage = "Nada é consultado até você pedir.";
    [ObservableProperty] private bool _isBusy;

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

    /// <summary>Lê só a lista local de fontes.</summary>
    public void LoadSources()
    {
        Sources.Clear();
        foreach (var source in AgentSkillsService.GetConfiguredSources())
            Sources.Add(source);
    }

    partial void OnSelectedSkillChanged(SkillItem? value) => Preview = "";

    partial void OnProviderChanged(IAgentPluginService? value)
    {
        Plugins.Clear();
        Marketplaces.Clear();
    }

    [RelayCommand]
    private void Cancel() => _operation?.Cancel();

    [RelayCommand]
    private Task AddSourceAsync() => RunAsync(async (progress, token) =>
    {
        var result = await _service.AddSourceAsync(SourceInput, progress, token);
        LoadSources();
        SourceInput = "";
        StatusMessage = result.Added ? $"Fonte {result.Source.Name} adicionada." : $"{result.Source.Name} já estava na lista.";
    });

    [RelayCommand]
    private void RemoveSource()
    {
        if (SelectedSource is not { } source)
            return;

        _service.RemoveSource(source);
        LoadSources();
        StatusMessage = $"Fonte {source.Name} removida. As skills instaladas continuam.";
    }

    [RelayCommand]
    private Task DiscoverAsync() => RunAsync(async (progress, token) =>
        Show(await Task.Run(() => _service.Search(Query.Trim(), progress, token, filterSources: Query.Trim().Length > 0), token),
            "skill(s) disponível(is)"));

    [RelayCommand]
    private Task ListInstalledAsync() => RunAsync(async (_, token) =>
        Show(await Task.Run(() => _service.ListInstalled(token), token), "skill(s) instalada(s)", installed: true));

    [RelayCommand]
    private Task CheckUpdatesAsync() => RunAsync(async (progress, token) =>
        Show(await Task.Run(() => _service.CheckUpdates(progress, token), token), "atualização(ões)", update: true));

    private void Show(IReadOnlyList<SkillItem> items, string noun, bool installed = false, bool update = false)
    {
        SelectedSkill = null;
        Skills.Clear();
        foreach (var item in items.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
            Skills.Add(item with { IsInstalled = installed || update, HasUpdate = update });
        StatusMessage = $"{Skills.Count} {noun}.";
    }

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
        Skills.Remove(skill);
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
        StatusMessage = $"{skill.Name} atualizada.";
    });

    [RelayCommand]
    private Task RemoveSkillAsync() => RunAsync(async (progress, token) =>
    {
        if (SelectedSkill is not { IsInstalled: true } skill
            || !await _confirm("Remover skill", $"Remover {skill.Name} de todos os agentes?", "Remover"))
            return;

        await _service.PerformAsync(skill, SkillAction.Remove, progress, token);
        Skills.Remove(skill);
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
