// Porte adaptado de UniGetUI.Avalonia.ViewModels.MainWindowViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// Nesta etapa o shell é ligado ao WinProvision.Next: navegação, estado da barra lateral e barra de operações
// (operações da sessão no MultiProviderOrchestrator). O conteúdo de cada página entra nos blocos 32 a 36.
using System.Collections.ObjectModel;
using System.Linq;
using WinProvision.Gui.Features.History;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shell;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private const int ExpandedSidebarWidth = 250;
    private const int RailSidebarWidth = 64;
    private const double DockThreshold = 1600;
    private const double RailThreshold = 800;
    private static readonly TimeSpan ClearSuccessfulDelay = TimeSpan.FromSeconds(5);

    private readonly MultiProviderOrchestrator _orchestrator;
    private readonly IGlobalSearchTarget? _globalSearchTarget;

    private readonly Action<Action> _dispatch;
    private readonly Func<Task<bool>> _keepSuccessful;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly OperationActions _actions;

    public MainWindowViewModel(
        MultiProviderOrchestrator orchestrator,
        IGlobalSearchTarget? globalSearchTarget = null,
        Action<Action>? dispatch = null,
        Func<Task<bool>>? keepSuccessful = null,
        Func<TimeSpan, Task>? delay = null)
    {
        _dispatch = dispatch ?? (action => action());
        _keepSuccessful = keepSuccessful ?? (() => Task.FromResult(false));
        _delay = delay ?? Task.Delay;
        _actions = new OperationActions(orchestrator);
        _orchestrator = orchestrator;
        _globalSearchTarget = globalSearchTarget;
        // Barra lateral: seções principais no topo; Gerenciadores e Configurações no rodapé; LAN e Logs no menu "Mais".
        NavItems = new ObservableCollection<NavItem>(
        [
            new NavItem(NavKeys.Discover, "Descobrir Pacotes", Symbol("globe_search_24_regular.svg"), "BLOCO-32"),
            new NavItem(NavKeys.Updates, "Atualizações de Software", Symbol("arrow_sync_24_regular.svg"), "BLOCO-33"),
            new NavItem(NavKeys.Installed, "Pacotes Instalados", Symbol("phone_desktop_24_regular.svg"), "BLOCO-33"),
            new NavItem(NavKeys.Bundles, "Coleção de Pacotes", Symbol("box_arrow_up_24_regular.svg"), "BLOCO-34"),
            new NavItem(NavKeys.Provisioning, "Provisionamento", Symbol("document_24_regular.svg"), "BLOCO-35"),
        ]);
        FooterNavItems = new ObservableCollection<NavItem>(
        [
            new NavItem(NavKeys.Settings, "Configurações", Symbol("settings_24_regular.svg"), "BLOCO-36"),
            new NavItem(NavKeys.Managers, "Gerenciadores de Pacotes", Symbol("arrow_sync_circle_24_regular.svg"), "BLOCO-35"),
        ]);
        MoreNavItems = new ObservableCollection<NavItem>(
        [
            new NavItem(NavKeys.History, "Histórico de operações", Icon("history_20_regular.svg"), "BLOCO-38"),
            new NavItem(NavKeys.Lan, "LAN", Icon("globe_20_regular.svg"), "BLOCO-35"),
            new NavItem(NavKeys.Logs, "Logs", Icon("document_search_20_regular.svg"), "BLOCO-35"),
        ]);
        // Extensões: fora do menu até serem ativadas em Configurações > Extensões (BLOCO-65).
        _extensionItems =
        [
            new NavItem(NavKeys.WindowsUpdate, "Windows Update", Symbol("arrow_sync_circle_24_regular.svg"), "BLOCO-63"),
            new NavItem(NavKeys.Drivers, "Drivers", Symbol("phone_desktop_24_regular.svg"), "BLOCO-63"),
            new NavItem(NavKeys.AgentSkills, "Agent Skills", Symbol("document_24_regular.svg"), "BLOCO-64"),
            new NavItem(NavKeys.GitRepositories, "Repositórios Git", Symbol("box_arrow_up_24_regular.svg"), "BLOCO-63"),
        ];
        _selectedNav = NavItems[0];
        Operations = new ObservableCollection<OperationItemViewModel>();
        orchestrator.OperationStarted += run => _dispatch(() => Track(run));
    }

    public ObservableCollection<NavItem> NavItems { get; }

    private readonly NavItem[] _extensionItems;

    private ExtensionSettings _enabledExtensions = new();
    private readonly HashSet<string> _pinned = [];

    /// <summary>As extensões fixadas mudaram: quem hospeda grava o texto nas preferências.</summary>
    public event Action<string>? PinnedExtensionsChanged;

    /// <summary>Como no UniGetUI, uma extensão ativada entra no menu "Mais"; fixada, vai para a barra lateral.</summary>
    public void SetExtensions(ExtensionSettings enabled)
    {
        ArgumentNullException.ThrowIfNull(enabled);
        _enabledExtensions = enabled;
        ArrangeExtensions();
    }

    /// <summary>Restaura as extensões fixadas gravadas nas preferências.</summary>
    public void RestorePinnedExtensions(string pinned)
    {
        ArgumentNullException.ThrowIfNull(pinned);
        _pinned.Clear();
        _pinned.UnionWith(pinned.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        ArrangeExtensions();
    }

    /// <summary>Extensões ativadas, na ordem padrão, estejam na barra lateral ou em "Mais".</summary>
    public IEnumerable<NavItem> EnabledExtensionItems => _extensionItems.Where(IsEnabled);

    public bool IsPinned(NavItem item) => NavItems.Contains(item);

    public void SetPinned(NavItem item, bool pinned)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!_extensionItems.Contains(item) || !(pinned ? _pinned.Add(item.Key) : _pinned.Remove(item.Key)))
            return;

        ArrangeExtensions();
        PinnedExtensionsChanged?.Invoke(string.Join(',', _pinned.Order(StringComparer.Ordinal)));
    }

    private bool IsEnabled(NavItem item) => item.Key switch
    {
        NavKeys.WindowsUpdate => _enabledExtensions.WindowsUpdate,
        NavKeys.Drivers => _enabledExtensions.Drivers,
        NavKeys.AgentSkills => _enabledExtensions.AgentSkills,
        NavKeys.GitRepositories => _enabledExtensions.GitRepositories,
        _ => false,
    };

    private void ArrangeExtensions()
    {
        var sidebar = NavItems.Count(item => !_extensionItems.Contains(item));
        var more = 0;
        foreach (var item in _extensionItems)
        {
            var enabled = IsEnabled(item);
            var pinned = enabled && _pinned.Contains(item.Key);
            Place(NavItems, item, pinned, ref sidebar);
            Place(MoreNavItems, item, enabled && !pinned, ref more);
        }

        static void Place(ObservableCollection<NavItem> list, NavItem item, bool belongs, ref int position)
        {
            if (!belongs)
            {
                list.Remove(item);
                return;
            }

            if (!list.Contains(item))
                list.Insert(position, item);
            position++;
        }
    }

    /// <summary>Itens fixos no rodapé da barra lateral (Gerenciadores, Configurações).</summary>
    public ObservableCollection<NavItem> FooterNavItems { get; }

    /// <summary>Itens do menu "Mais": extensões ativadas e não fixadas, histórico, LAN e Logs.</summary>
    public ObservableCollection<NavItem> MoreNavItems { get; }

    public ObservableCollection<OperationItemViewModel> Operations { get; }

    /// <summary>Disparado quando a seção selecionada muda (ex.: para carregar a página ao entrar nela).</summary>
    public event Action<NavItem>? NavigationChanged;

    private readonly Stack<NavItem> _history = new();
    private bool _navigatingBack;

    partial void OnSelectedNavChanged(NavItem? oldValue, NavItem newValue)
    {
        if (!_navigatingBack && oldValue is not null)
        {
            _history.Push(oldValue);
            OnPropertyChanged(nameof(CanGoBack));
        }

        // Fora do modo ancorado o painel é sobreposto: navegar fecha, como no UniGetUI.
        if (!IsDocked)
            IsNavExpanded = false;

        NavigationChanged?.Invoke(newValue);
    }

    public bool CanGoBack => _history.Count > 0;

    [RelayCommand]
    private void NavigateBack()
    {
        // Uma extensão desativada depois de visitada sai do histórico.
        NavItem? previous;
        do
        {
            if (!_history.TryPop(out previous))
                return;
        }
        while (_extensionItems.Contains(previous) && !IsEnabled(previous));

        _navigatingBack = true;
        SelectedNav = previous;
        _navigatingBack = false;
        OnPropertyChanged(nameof(CanGoBack));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPageTitle))]
    [NotifyPropertyChangedFor(nameof(CurrentPageNote))]
    [NotifyPropertyChangedFor(nameof(IsDiscoverSelected))]
    [NotifyPropertyChangedFor(nameof(IsUpdatesSelected))]
    [NotifyPropertyChangedFor(nameof(IsInstalledSelected))]
    [NotifyPropertyChangedFor(nameof(IsBundlesSelected))]
    [NotifyPropertyChangedFor(nameof(IsProvisioningSelected))]
    [NotifyPropertyChangedFor(nameof(IsManagersSelected))]
    [NotifyPropertyChangedFor(nameof(IsLanSelected))]
    [NotifyPropertyChangedFor(nameof(IsLogsSelected))]
    [NotifyPropertyChangedFor(nameof(IsSettingsSelected))]
    [NotifyPropertyChangedFor(nameof(IsHistorySelected))]
    [NotifyPropertyChangedFor(nameof(IsWindowsUpdateSelected))]
    [NotifyPropertyChangedFor(nameof(IsDriversSelected))]
    [NotifyPropertyChangedFor(nameof(IsAgentSkillsSelected))]
    [NotifyPropertyChangedFor(nameof(IsGitRepositoriesSelected))]
    [NotifyPropertyChangedFor(nameof(GlobalSearchPlaceholder))]
    [NotifyPropertyChangedFor(nameof(IsPlaceholderSelected))]
    private NavItem _selectedNav;

    /// <summary>Texto da busca global (barra superior). Enter envia à página Descobrir.</summary>
    [ObservableProperty]
    private string _globalQueryText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    [NotifyPropertyChangedFor(nameof(SidebarLabelsVisible))]
    [NotifyPropertyChangedFor(nameof(OverlayActive))]
    private bool _isNavExpanded;

    /// <summary>Largura da janela, informada pelo shell. A partir de 1600 px o painel fica ancorado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDocked))]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    [NotifyPropertyChangedFor(nameof(SidebarLabelsVisible))]
    [NotifyPropertyChangedFor(nameof(OverlayActive))]
    private double _windowWidth = 1450;

    public bool IsDocked => WindowWidth >= DockThreshold;

    public bool OverlayActive => !IsDocked && IsNavExpanded;

    // Ao cruzar o limite, o painel abre quando ancora e recolhe quando deixa de ancorar (como no UniGetUI).
    partial void OnWindowWidthChanged(double oldValue, double newValue)
    {
        if (oldValue >= DockThreshold != newValue >= DockThreshold)
            IsNavExpanded = newValue >= DockThreshold;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowFailedOperationBadge))]
    private bool _operationsPanelExpanded = true;

    public string TitleBarText { get; } = "WinProvision Store";

    public string GlobalSearchPlaceholder =>
        IsHistorySelected ? "Pesquisar histórico de operações" : "Pesquisar pacotes";

    /// <summary>A busca global está sempre ativa: envia a consulta à página Descobrir (BLOCO-32c).</summary>
    public bool GlobalSearchEnabled { get; } = true;

    public bool IsDiscoverSelected => SelectedNav.Key == NavKeys.Discover;

    public bool IsUpdatesSelected => SelectedNav.Key == NavKeys.Updates;

    public bool IsInstalledSelected => SelectedNav.Key == NavKeys.Installed;

    public bool IsBundlesSelected => SelectedNav.Key == NavKeys.Bundles;

    public bool IsProvisioningSelected => SelectedNav.Key == NavKeys.Provisioning;

    public bool IsManagersSelected => SelectedNav.Key == NavKeys.Managers;

    public bool IsLanSelected => SelectedNav.Key == NavKeys.Lan;

    public bool IsLogsSelected => SelectedNav.Key == NavKeys.Logs;

    public bool IsSettingsSelected => SelectedNav.Key == NavKeys.Settings;

    public bool IsHistorySelected => SelectedNav.Key == NavKeys.History;

    public bool IsWindowsUpdateSelected => SelectedNav.Key == NavKeys.WindowsUpdate;

    public bool IsAgentSkillsSelected => SelectedNav.Key == NavKeys.AgentSkills;

    public bool IsDriversSelected => SelectedNav.Key == NavKeys.Drivers;

    public bool IsGitRepositoriesSelected => SelectedNav.Key == NavKeys.GitRepositories;

    /// <summary>Páginas ainda não portadas mostram o texto de planejamento no lugar do conteúdo.</summary>
    public bool IsPlaceholderSelected => !(IsDiscoverSelected || IsUpdatesSelected || IsInstalledSelected || IsBundlesSelected
        || IsProvisioningSelected || IsManagersSelected || IsLanSelected || IsLogsSelected || IsSettingsSelected
        || IsHistorySelected || IsWindowsUpdateSelected || IsDriversSelected || IsAgentSkillsSelected || IsGitRepositoriesSelected);

    /// <summary>Atualiza o badge da seção Atualizações com a quantidade de atualizações pendentes.</summary>
    public void SetUpdatesCount(int count) => Item(NavKeys.Updates).BadgeCount = count;

    public int SidebarWidth => IsDocked && IsNavExpanded
        ? ExpandedSidebarWidth
        : WindowWidth >= RailThreshold ? RailSidebarWidth : 0;

    public bool SidebarLabelsVisible => IsDocked && IsNavExpanded;

    public string CurrentPageTitle => SelectedNav.Title;

    public string CurrentPageNote =>
        $"Esta página é portada no {SelectedNav.PlannedBlock}. O shell, a navegação e a barra de operações já estão ligados ao motor.";

    public string OperationsHeaderText =>
        $"{Operations.Count(item => item.IsFinished)} de {Operations.Count} operações concluídas";

    public bool OperationsPanelVisible => Operations.Count > 0;

    public bool CanCancelAllOperations => Operations.Any(item => !item.IsFinished);

    /// <summary>Ponto de alerta no botão do painel recolhido quando há falha.</summary>
    public bool ShowFailedOperationBadge => !OperationsPanelExpanded && Operations.Any(item => item.IsFailed);

    /// <summary>A seção com a chave pedida, esteja no topo, no rodapé ou no menu "Mais".</summary>
    public NavItem Item(string key) => NavItems.Concat(FooterNavItems).Concat(MoreNavItems).First(item => item.Key == key);

    /// <summary>Abre a seção pela chave (atalhos entre páginas).</summary>
    public void Navigate(string key) => SelectedNav = Item(key);

    /// <summary>Seleciona uma seção, vinda da barra lateral ou do menu "Mais".</summary>
    public void SelectNav(NavItem item) => SelectedNav = item;

    /// <summary>Enter na busca global: abre a página Descobrir e envia a consulta digitada.</summary>
    public void SubmitGlobalSearch()
    {
        if (_globalSearchTarget is null)
            return;

        Navigate(NavKeys.Discover);
        _globalSearchTarget.SubmitGlobalSearch(GlobalQueryText.Trim());
    }

    [RelayCommand]
    private void ToggleSidebar() => IsNavExpanded = !IsNavExpanded;

    [RelayCommand]
    private void ToggleOperationsPanel() => OperationsPanelExpanded = !OperationsPanelExpanded;

    [RelayCommand]
    private void CancelAllOperations()
    {
        foreach (var item in Operations.ToList())
            item.Run.Cancel();
    }

    [RelayCommand]
    private void RetryFailedOperations()
    {
        foreach (var item in Operations.Where(item => item.IsFailed).ToList())
            Retry(item, interactive: false);
    }

    [RelayCommand]
    private void ClearSuccessfulOperations() => RemoveWhere(item => item.IsSucceeded);

    [RelayCommand]
    private void ClearFinishedOperations() => RemoveWhere(item => item.IsFinished);

    /// <summary>Repete uma operação com falha: o cartão antigo sai e a nova entra no fim da fila.</summary>
    public void Retry(OperationItemViewModel item, bool interactive)
    {
        ArgumentNullException.ThrowIfNull(item);
        Remove(item);
        _ = _actions.RetryAsync(item.Run, interactive);
    }

    public void Remove(OperationItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (Operations.Remove(item))
        {
            item.Detach();
            NotifyOperations();
        }
    }

    private void RemoveWhere(Func<OperationItemViewModel, bool> predicate)
    {
        foreach (var item in Operations.Where(predicate).ToList())
            Remove(item);
    }

    private void Track(OperationRun run)
    {
        var item = new OperationItemViewModel(run, _dispatch, Remove);
        item.StateChanged += OnOperationStateChanged;
        Operations.Add(item);
        NotifyOperations();
        // A operação pode ter terminado antes de o cartão existir (ex.: provedor indisponível).
        item.Refresh();
    }

    private void OnOperationStateChanged(OperationItemViewModel item)
    {
        NotifyOperations();
        if (item.IsSucceeded)
            _ = ClearAfterDelayAsync(item);
    }

    private async Task ClearAfterDelayAsync(OperationItemViewModel item)
    {
        if (await _keepSuccessful())
            return;

        await _delay(ClearSuccessfulDelay);
        _dispatch(() => Remove(item));
    }

    private void NotifyOperations()
    {
        OnPropertyChanged(nameof(OperationsHeaderText));
        OnPropertyChanged(nameof(OperationsPanelVisible));
        OnPropertyChanged(nameof(CanCancelAllOperations));
        OnPropertyChanged(nameof(ShowFailedOperationBadge));
    }

    private static string Symbol(string file) => $"avares://WinProvision.Gui/Assets/Symbols/{file}";

    private static string Icon(string file) => $"avares://WinProvision.Gui/Assets/Icons/fluent/mcp/{file}";
}
