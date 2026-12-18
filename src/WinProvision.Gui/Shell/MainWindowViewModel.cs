// Porte adaptado de UniGetUI.Avalonia.ViewModels.MainWindowViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// Nesta etapa o shell é ligado ao WinProvision.Next: navegação, estado da barra lateral e barra de operações
// (operações da sessão no MultiProviderOrchestrator). O conteúdo de cada página entra nos blocos 32 a 36.
using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using System.Linq;
using WinProvision.Gui.Features.History;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Core.Storage;

namespace WinProvision.Gui.Shell;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private const int ExpandedSidebarWidth = 250;
    private const int RailSidebarWidth = 64;
    private const double DockThreshold = 1600;
    private const double RailThreshold = 800;
    private static readonly TimeSpan ClearSuccessfulDelay = TimeSpan.FromSeconds(5);

    private readonly MultiProviderOrchestrator _orchestrator;
    private readonly Dictionary<string, ISearchBoxPage> _searchPages = [];
    private bool _syncingSearch;

    private readonly Action<Action> _dispatch;
    private readonly Func<Task<bool>> _keepSuccessful;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly OperationActions _actions;

    public MainWindowViewModel(
        MultiProviderOrchestrator orchestrator,
        Action<Action>? dispatch = null,
        Func<Task<bool>>? keepSuccessful = null,
        Func<TimeSpan, Task>? delay = null)
    {
        _dispatch = dispatch ?? (action => action());
        _keepSuccessful = keepSuccessful ?? (() => Task.FromResult(false));
        _delay = delay ?? Task.Delay;
        _actions = new OperationActions(orchestrator);
        _orchestrator = orchestrator;
        // Barra lateral como no UniGetUI: páginas móveis no topo; Configurações, Gerenciadores e "Mais" no rodapé.
        // As páginas enviadas a "Mais" viram blocos naquela página; Histórico e Logs são ferramentas fixas dela.
        NavItem[] main =
        [
            new(NavKeys.Discover, Localizer.T("Discover packages"), Symbol("globe_search_24_regular.svg"), "BLOCO-32"),
            new(NavKeys.Updates, Localizer.T("Software updates"), Symbol("arrow_sync_24_regular.svg"), "BLOCO-33"),
            new(NavKeys.Installed, Localizer.T("Installed packages"), Symbol("phone_desktop_24_regular.svg"), "BLOCO-33"),
            new(NavKeys.Bundles, Localizer.T("Package collection"), Symbol("box_arrow_up_24_regular.svg"), "BLOCO-34"),
        ];
        // Extensões: fora do menu até serem ativadas em Configurações > Extensões (BLOCO-65).
        _extensionItems =
        [
            new(NavKeys.WindowsUpdate, "Windows Update", Symbol("arrow_sync_circle_24_regular.svg"), "BLOCO-63") { ProviderIconId = ProviderIcons.WindowsUpdate },
            new(NavKeys.Drivers, "Drivers", Symbol("phone_desktop_24_regular.svg"), "BLOCO-63"),
            new(NavKeys.AgentSkills, "Agent Skills", Symbol("document_24_regular.svg"), "BLOCO-64"),
            new(NavKeys.GitRepositories, Localizer.T("Git repositories"), Symbol("box_arrow_up_24_regular.svg"), "BLOCO-63") { ProviderIconId = ProviderIcons.Git },
            new(NavKeys.Provisioning, Localizer.T("Provisioning"), Symbol("document_24_regular.svg"), "BLOCO-35"),
            new(NavKeys.Lan, "LAN", Icon("globe_20_regular.svg"), "BLOCO-35"),
            new(NavKeys.Office, "Office", Icon("apps_20_regular.svg"), "BLOCO-86") { ProviderIconId = ProviderIcons.Office },
        ];
        _movable = [.. main, .. _extensionItems];
        NavItems = new ObservableCollection<NavItem>(main);
        MoreNavItems = [];
        MoreItem = new NavItem(NavKeys.More, Localizer.T("More"), Icon("more_horizontal_16_regular.svg"), "BLOCO-67");
        FooterNavItems = new ObservableCollection<NavItem>(
        [
            new NavItem(NavKeys.Settings, Localizer.T("Settings"), Symbol("settings_24_regular.svg"), "BLOCO-36"),
            new NavItem(NavKeys.Managers, Localizer.T("Package managers"), Symbol("arrow_sync_circle_24_regular.svg"), "BLOCO-35"),
            MoreItem,
        ]);
        ToolItems =
        [
            new NavItem(NavKeys.History, Localizer.T("Operation history"), Icon("history_20_regular.svg"), "BLOCO-38"),
            new NavItem(NavKeys.Logs, "Logs", Icon("document_search_20_regular.svg"), "BLOCO-35"),
        ];
        _order = [.. _movable.Select(item => item.Key)];
        _more = DefaultMore();
        ArrangePages();
        foreach (var item in _movable)
            item.PropertyChanged += (_, _) => UpdateMoreBadge();
        _selectedNav = NavItems[0];
        Operations = new ObservableCollection<OperationItemViewModel>();
        orchestrator.OperationStarted += run => _dispatch(() => Track(run));
    }

    /// <summary>Páginas móveis que estão na barra lateral, na ordem escolhida.</summary>
    public ObservableCollection<NavItem> NavItems { get; }

    private readonly NavItem[] _extensionItems;
    private readonly NavItem[] _movable;

    // Ordem completa e conteúdo de "Mais", inclusive extensões desligadas: religar devolve ao mesmo lugar.
    private List<string> _order;
    private List<string> _more;
    private ExtensionSettings _enabledExtensions = new();

    /// <summary>A disposição mudou por ação do usuário: quem hospeda grava nas preferências.</summary>
    public event Action<NavigationSettings>? NavigationLayoutChanged;

    /// <summary>Pedido do estado vazio de "Mais": abrir Configurações &gt; Extensões.</summary>
    public event Action? ExtensionsRequested;

    public void SetExtensions(ExtensionSettings enabled)
    {
        ArgumentNullException.ThrowIfNull(enabled);
        _enabledExtensions = enabled;
        ArrangePages();
    }

    /// <summary>Restaura a disposição gravada. Sem gravação, vale a padrão mais as fixadas dos blocos 65/66.</summary>
    public void RestoreNavigation(NavigationSettings stored, string legacyPinned = "")
    {
        ArgumentNullException.ThrowIfNull(stored);
        var known = _movable.Select(item => item.Key).ToList();
        var order = Parse(stored.Order).Where(known.Contains).ToList();
        _order = [.. order, .. known.Where(key => !order.Contains(key))];
        _more = stored.More is null
            ? [.. DefaultMore().Except(Parse(legacyPinned))]
            : [.. Parse(stored.More).Where(known.Contains)];
        // Extensão criada depois da disposição gravada entra em "Mais", como as outras, e não na barra lateral.
        if (stored.More is not null)
            _more.AddRange(DefaultMore().Where(key => !Parse(stored.Order).Contains(key) && !_more.Contains(key)));
        ArrangePages();
    }

    public static bool IsExtensionKey(string key) =>
        key is NavKeys.WindowsUpdate or NavKeys.Drivers or NavKeys.AgentSkills or NavKeys.GitRepositories or NavKeys.Provisioning or NavKeys.Lan or NavKeys.Office;

    /// <summary>Há extensão desligada, ou seja, ainda há página para acrescentar.</summary>
    public bool HasDisabledExtensions => !_extensionItems.All(IsEnabled);

    public bool IsMovable(NavItem item) => _movable.Contains(item);

    /// <summary>Páginas móveis disponíveis (extensões desligadas ficam de fora), na ordem padrão.</summary>
    public IEnumerable<NavItem> AvailablePages => _movable.Where(IsEnabled);

    public void ReorderNavigationPages(IReadOnlyList<NavItem> pages)
    {
        Merge(_order, [.. pages.Select(item => item.Key)]);
        CommitLayout();
    }

    public void ReorderMorePages(IReadOnlyList<NavItem> pages)
    {
        Merge(_more, [.. pages.Select(item => item.Key)]);
        CommitLayout();
    }

    /// <summary>Envia a página a "Mais". A barra lateral nunca fica vazia.</summary>
    public void MovePageToMore(NavItem page, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!IsMovable(page) || (NavItems.Contains(page) && NavItems.Count == 1))
            return;

        var visible = MoreNavItems.Where(item => item != page).Select(item => item.Key).ToList();
        visible.Insert(Math.Clamp(index ?? visible.Count, 0, visible.Count), page.Key);
        _more.Remove(page.Key);
        _more.Add(page.Key);
        Merge(_more, visible);
        CommitLayout();
    }

    public void PinPageToSidebar(NavItem page, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!IsMovable(page))
            return;

        var visible = NavItems.Where(item => item != page).Select(item => item.Key).ToList();
        visible.Insert(Math.Clamp(index ?? visible.Count, 0, visible.Count), page.Key);
        _more.Remove(page.Key);
        // A página pode vir de qualquer ponto da ordem: ela é reposta logo após o vizinho escolhido.
        _order.Remove(page.Key);
        var position = visible.IndexOf(page.Key);
        _order.Insert(position == 0 ? 0 : _order.IndexOf(visible[position - 1]) + 1, page.Key);
        CommitLayout();
    }

    /// <summary>Chave da seção para o valor gravado em "Página inicial"; <c>default</c> e valores desconhecidos abrem Descobrir.</summary>
    public static string ResolveStartPage(string stored) => stored switch
    {
        "updates" => NavKeys.Updates,
        "installed" => NavKeys.Installed,
        "bundles" => NavKeys.Bundles,
        "settings" => NavKeys.Settings,
        _ => NavKeys.Discover,
    };

    /// <summary>Abre a página inicial escolhida, a menos que o usuário já tenha ido a outra (ex.: arquivo de coleção).</summary>
    public void OpenStartPage(string stored)
    {
        var key = ResolveStartPage(stored);
        if (SelectedNav.Key == NavKeys.Discover && key != NavKeys.Discover)
            Navigate(key);
    }

    public void ResetNavigationPages()
    {
        _order = [.. _movable.Select(item => item.Key)];
        _more = DefaultMore();
        CommitLayout();
    }

    public void RequestExtensions() => ExtensionsRequested?.Invoke();

    private List<string> DefaultMore() => [.. _extensionItems.Select(item => item.Key)];

    private static string[] Parse(string keys) =>
        [.. keys.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct()];

    // Porte de NavigationPageOrder.Merge: reordena só as chaves visíveis, mantendo as ocultas onde estavam.
    private static void Merge(List<string> full, List<string> visible)
    {
        var next = 0;
        for (var i = 0; i < full.Count && next < visible.Count; i++)
        {
            if (visible.Contains(full[i]))
                full[i] = visible[next++];
        }
    }

    private void CommitLayout()
    {
        ArrangePages();
        NavigationLayoutChanged?.Invoke(new NavigationSettings { Order = string.Join(',', _order), More = string.Join(',', _more) });
    }

    private bool IsEnabled(NavItem item) => item.Key switch
    {
        NavKeys.WindowsUpdate => _enabledExtensions.WindowsUpdate,
        NavKeys.Drivers => _enabledExtensions.Drivers,
        NavKeys.AgentSkills => _enabledExtensions.AgentSkills,
        NavKeys.GitRepositories => _enabledExtensions.GitRepositories,
        NavKeys.Provisioning => _enabledExtensions.Provisioning,
        NavKeys.Lan => _enabledExtensions.Lan,
        NavKeys.Office => _enabledExtensions.Office,
        _ => true,
    };

    private void ArrangePages()
    {
        Sync(NavItems, _order.Where(key => !_more.Contains(key)));
        Sync(MoreNavItems, _more);
        UpdateMoreBadge();
        OnPropertyChanged(nameof(SidebarSelection));

        void Sync(ObservableCollection<NavItem> list, IEnumerable<string> keys)
        {
            var wanted = keys.Select(key => _movable.First(item => item.Key == key)).Where(IsEnabled).ToList();
            foreach (var item in list.Except(wanted).ToList())
                list.Remove(item);
            for (var i = 0; i < wanted.Count; i++)
            {
                var from = list.IndexOf(wanted[i]);
                if (from < 0)
                    list.Insert(i, wanted[i]);
                else if (from != i)
                    list.Move(from, i);
            }
        }
    }

    private void UpdateMoreBadge() => MoreItem.ShowDot = MoreNavItems.Any(item => item.HasBadge);

    /// <summary>Itens fixos no rodapé da barra lateral (Configurações, Gerenciadores, Mais).</summary>
    public ObservableCollection<NavItem> FooterNavItems { get; }

    /// <summary>Páginas móveis enviadas a "Mais": os blocos da seção Páginas.</summary>
    public ObservableCollection<NavItem> MoreNavItems { get; }

    /// <summary>Ferramentas fixas da página "Mais".</summary>
    public IReadOnlyList<NavItem> ToolItems { get; }

    public NavItem MoreItem { get; }

    /// <summary>Item marcado na barra: "Mais" representa as páginas alcançadas por ele.</summary>
    public NavItem SidebarSelection =>
        MoreNavItems.Contains(SelectedNav) || ToolItems.Contains(SelectedNav) ? MoreItem : SelectedNav;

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

        ShowSearchOf(newValue.Key);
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
        while (!IsEnabled(previous));

        _navigatingBack = true;
        SelectedNav = previous;
        _navigatingBack = false;
        OnPropertyChanged(nameof(CanGoBack));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SidebarSelection))]
    [NotifyPropertyChangedFor(nameof(IsMoreSelected))]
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
    [NotifyPropertyChangedFor(nameof(IsOfficeSelected))]
    [NotifyPropertyChangedFor(nameof(IsPlaceholderSelected))]
    private NavItem _selectedNav;

    /// <summary>Texto da caixa da barra de título: sempre a consulta da página aberta.</summary>
    [ObservableProperty]
    private string _globalQueryText = "";

    partial void OnGlobalQueryTextChanged(string value)
    {
        if (!_syncingSearch && CurrentSearch is { } page)
            page.SearchQuery = value ?? "";
    }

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

    /// <summary>Modo do menu (BLOCO-109): <c>auto</c>, <c>docked</c> (sempre ancorado) ou <c>overlay</c> (sempre deslizante).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDocked))]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    [NotifyPropertyChangedFor(nameof(SidebarLabelsVisible))]
    [NotifyPropertyChangedFor(nameof(OverlayActive))]
    private string _navMenuMode = "auto";

    public bool IsDocked => IsDockedAt(WindowWidth, NavMenuMode);

    public bool OverlayActive => !IsDocked && IsNavExpanded;

    /// <summary>Decide se o menu fica ancorado numa largura de janela, conforme o modo escolhido.</summary>
    public static bool IsDockedAt(double width, string mode) => mode switch
    {
        "docked" => width >= RailThreshold,
        "overlay" => false,
        _ => width >= DockThreshold,
    };

    // Ao cruzar o limite, o painel abre quando ancora e recolhe quando deixa de ancorar (como no UniGetUI).
    partial void OnWindowWidthChanged(double oldValue, double newValue)
    {
        var was = IsDockedAt(oldValue, NavMenuMode);
        var now = IsDockedAt(newValue, NavMenuMode);
        if (was != now)
            IsNavExpanded = now;
    }

    partial void OnNavMenuModeChanged(string value) => IsNavExpanded = IsDockedAt(WindowWidth, value);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowFailedOperationBadge))]
    private bool _operationsPanelExpanded = true;

    private const string AppName = "WinProvision Store";

    [ObservableProperty]
    private string _titleBarText = AppName;

    /// <summary>BLOCO-128: acrescenta a versão ao título quando a opção experimental está ligada.</summary>
    public void SetTitleBarVersionVisible(bool visible) =>
        TitleBarText = visible && typeof(MainWindowViewModel).Assembly.GetName().Version?.ToString(3) is { } version
            ? $"{AppName} {version}"
            : AppName;

    private ISearchBoxPage? CurrentSearch => _searchPages.GetValueOrDefault(SelectedNav.Key);

    public string GlobalSearchPlaceholder => CurrentSearch?.SearchBoxPlaceholder ?? "";

    public bool GlobalSearchEnabled => CurrentSearch is not null;

    /// <summary>Liga a busca de uma página à caixa da barra de título.</summary>
    public void RegisterSearchPage(string key, ISearchBoxPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _searchPages[key] = page;
        page.SearchQueryChanged += () =>
        {
            if (SelectedNav.Key == key)
                ShowSearchOf(key);
        };
        if (SelectedNav.Key == key)
            ShowSearchOf(key);
    }

    private void ShowSearchOf(string key)
    {
        _syncingSearch = true;
        GlobalQueryText = _searchPages.GetValueOrDefault(key)?.SearchQuery ?? "";
        _syncingSearch = false;
        OnPropertyChanged(nameof(GlobalSearchPlaceholder));
        OnPropertyChanged(nameof(GlobalSearchEnabled));
    }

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

    public bool IsMoreSelected => SelectedNav.Key == NavKeys.More;

    public bool IsWindowsUpdateSelected => SelectedNav.Key == NavKeys.WindowsUpdate;

    public bool IsAgentSkillsSelected => SelectedNav.Key == NavKeys.AgentSkills;

    public bool IsDriversSelected => SelectedNav.Key == NavKeys.Drivers;

    public bool IsGitRepositoriesSelected => SelectedNav.Key == NavKeys.GitRepositories;

    public bool IsOfficeSelected => SelectedNav.Key == NavKeys.Office;

    /// <summary>Páginas ainda não portadas mostram o texto de planejamento no lugar do conteúdo.</summary>
    public bool IsPlaceholderSelected => !(IsDiscoverSelected || IsUpdatesSelected || IsInstalledSelected || IsBundlesSelected
        || IsProvisioningSelected || IsManagersSelected || IsLanSelected || IsLogsSelected || IsSettingsSelected
        || IsHistorySelected || IsMoreSelected || IsWindowsUpdateSelected || IsDriversSelected || IsAgentSkillsSelected || IsGitRepositoriesSelected || IsOfficeSelected);

    /// <summary>Atualiza o badge da seção Atualizações com a quantidade de atualizações pendentes.</summary>
    public void SetUpdatesCount(int count) => Item(NavKeys.Updates).BadgeCount = count;

    public int SidebarWidth => IsDocked && IsNavExpanded
        ? ExpandedSidebarWidth
        : WindowWidth >= RailThreshold ? RailSidebarWidth : 0;

    public bool SidebarLabelsVisible => IsDocked && IsNavExpanded;

    public string CurrentPageTitle => SelectedNav.Title;

    public string CurrentPageNote =>
        string.Format(Localizer.T("This page is ported in {0}. The shell, navigation and operations bar are already connected to the engine."), SelectedNav.PlannedBlock);

    public string OperationsHeaderText =>
        string.Format(Localizer.T("{0} of {1} operations completed"), Operations.Count(item => item.IsFinished), Operations.Count);

    public bool OperationsPanelVisible => Operations.Count > 0 || RestartPending;

    public bool CanCancelAllOperations => Operations.Any(item => !item.IsFinished);

    /// <summary>Ponto de alerta no botão do painel recolhido quando há falha.</summary>
    public bool ShowFailedOperationBadge => !OperationsPanelExpanded && Operations.Any(item => item.IsFailed);

    /// <summary>A seção com a chave pedida, esteja no topo, no rodapé ou no menu "Mais".</summary>
    public NavItem Item(string key) => NavItems.Concat(FooterNavItems).Concat(MoreNavItems).Concat(ToolItems).First(item => item.Key == key);

    /// <summary>Abre a seção pela chave (atalhos entre páginas).</summary>
    public void Navigate(string key) => SelectedNav = Item(key);

    /// <summary>Seleciona uma seção, vinda da barra lateral ou do menu "Mais".</summary>
    public void SelectNav(NavItem item) => SelectedNav = item;

    /// <summary>Enter (ou o botão) na caixa: a página aberta executa a própria busca.</summary>
    public void SubmitGlobalSearch() => CurrentSearch?.SubmitSearch();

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
        foreach (var item in Operations.Where(item => item.IsFailed
                     && (item.Run.Install is not null || item.Run.Uninstall is not null || item.Run.DownloadDirectory is not null)).ToList())
            Retry(item, RetryMode.Retry);
    }

    [RelayCommand]
    private void ClearSuccessfulOperations() => RemoveWhere(item => item.IsSucceeded);

    [RelayCommand]
    private void ClearFinishedOperations() => RemoveWhere(item => item.IsFinished);

    /// <summary>Repete uma operação com falha: o cartão antigo sai e a nova entra no fim da fila.</summary>
    public void Retry(OperationItemViewModel item, RetryMode mode)
    {
        ArgumentNullException.ThrowIfNull(item);
        Remove(item);
        _ = _actions.RetryAsync(item.Run, mode);
    }

    public void RunNow(OperationItemViewModel item) => _orchestrator.RunNow(item.Run);

    public void RunNext(OperationItemViewModel item) => _orchestrator.RunNext(item.Run);

    public void RunLast(OperationItemViewModel item) => _orchestrator.RunLast(item.Run);

    /// <summary>Motor das operações, para as ações do cartão (detalhes, opções, pasta).</summary>
    public MultiProviderOrchestrator Orchestrator => _orchestrator;

    /// <summary>Regras de atualizações ignoradas; nulo esconde a ação no cartão.</summary>
    public IgnoredUpdatesStore? IgnoredUpdates { get; set; }

    private PendingRebootStore? _pendingReboots;

    /// <summary>Pacotes aguardando reinício: liga o botão "Reiniciar" do painel.</summary>
    public PendingRebootStore? PendingReboots
    {
        get => _pendingReboots;
        set
        {
            _pendingReboots = value;
            if (value is not null)
                value.Changed += () => _dispatch(NotifyOperations);
            NotifyOperations();
        }
    }

    public bool RestartPending => PendingReboots?.Pending.Count > 0;

    public string RestartText => string.Format(Localizer.T("Restart ({0})"), PendingReboots?.Pending.Count ?? 0);

    /// <summary>Operações a repetir depois de reiniciar o computador; nulo desliga o recurso.</summary>
    public RetryAfterRestartStore? RetryAfterRestart { get; set; }

    /// <summary>Executa o que foi agendado antes do boot atual.</summary>
    public void RunDueRetries()
    {
        if (RetryAfterRestart is not { } store)
            return;

        foreach (var entry in store.TakeDue())
        {
            if (_actions.CanReRun(entry))
                _ = _actions.ReRunAsync(entry);
        }
    }

    /// <summary>Agenda (ou desagenda) a repetição de uma operação com falha.</summary>
    public void ToggleRetryAfterRestart(OperationItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (RetryAfterRestart is not { } store)
            return;

        if (store.IsQueued(item.Run.Identity))
            store.Cancel(item.Run.Identity);
        else if (_orchestrator.History.Find(item.Run) is { } entry)
            store.Queue(entry);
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
        // Uma nova tentativa do mesmo pacote substitui a que estava agendada para depois do reinício.
        RetryAfterRestart?.Cancel(run.Identity);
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
        OnPropertyChanged(nameof(RestartPending));
        OnPropertyChanged(nameof(RestartText));
    }

    private static string Symbol(string file) => $"avares://WinProvision.Gui/Assets/Icons/Symbols/{file}";

    private static string Icon(string file) => $"avares://WinProvision.Gui/Assets/Icons/fluent/mcp/{file}";
}
