// Porte adaptado de UniGetUI.Avalonia.ViewModels.MainWindowViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// Nesta etapa o shell é ligado ao WinProvision.Next: navegação, estado da barra lateral e barra de operações
// (operações da sessão no MultiProviderOrchestrator). O conteúdo de cada página entra nos blocos 32 a 36.
using System.Collections.ObjectModel;
using System.Linq;
using WinProvision.Gui.Features.History;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Gui.Shared;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shell;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private const int ExpandedSidebarWidth = 250;
    private const int RailSidebarWidth = 64;
    private const string DiscoverKey = "Discover";
    private const string UpdatesKey = "Updates";
    private const string InstalledKey = "Installed";
    private const string BundlesKey = "Bundles";
    private const string ProvisioningKey = "Provisioning";
    private const string ManagersKey = "Managers";
    private const string LanKey = "Lan";
    private const string LogsKey = "Logs";
    private const string SettingsKey = "Settings";
    private const string HistoryKey = "History";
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
            new NavItem("Discover", "Descobrir", Icon("search_20_regular.svg"), "BLOCO-32"),
            new NavItem("Updates", "Atualizações", Icon("arrow_sync_20_regular.svg"), "BLOCO-33"),
            new NavItem("Installed", "Instalados", Icon("apps_20_regular.svg"), "BLOCO-33"),
            new NavItem("Bundles", "Coleções", Icon("collections_20_regular.svg"), "BLOCO-34"),
            new NavItem("Provisioning", "Provisionamento", Icon("document_20_regular.svg"), "BLOCO-35"),
        ]);
        FooterNavItems = new ObservableCollection<NavItem>(
        [
            new NavItem("Managers", "Gerenciadores", Icon("archive_multiple_20_regular.svg"), "BLOCO-35"),
            new NavItem("Settings", "Configurações", Icon("settings_20_regular.svg"), "BLOCO-36"),
        ]);
        MoreNavItems = new ObservableCollection<NavItem>(
        [
            new NavItem("History", "Histórico de operações", Icon("history_20_regular.svg"), "BLOCO-38"),
            new NavItem("Lan", "LAN", Icon("globe_20_regular.svg"), "BLOCO-35"),
            new NavItem("Logs", "Logs", Icon("document_search_20_regular.svg"), "BLOCO-35"),
        ]);
        _selectedNav = NavItems[0];
        Operations = new ObservableCollection<OperationItemViewModel>();
        orchestrator.OperationStarted += run => _dispatch(() => Track(run));
    }

    public ObservableCollection<NavItem> NavItems { get; }

    /// <summary>Itens fixos no rodapé da barra lateral (Gerenciadores, Configurações).</summary>
    public ObservableCollection<NavItem> FooterNavItems { get; }

    /// <summary>Itens do menu "Mais" (LAN, Logs).</summary>
    public ObservableCollection<NavItem> MoreNavItems { get; }

    public ObservableCollection<OperationItemViewModel> Operations { get; }

    /// <summary>Disparado quando a seção selecionada muda (ex.: para carregar a página ao entrar nela).</summary>
    public event Action<NavItem>? NavigationChanged;

    partial void OnSelectedNavChanged(NavItem value) => NavigationChanged?.Invoke(value);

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
    [NotifyPropertyChangedFor(nameof(GlobalSearchPlaceholder))]
    [NotifyPropertyChangedFor(nameof(IsPlaceholderSelected))]
    private NavItem _selectedNav;

    /// <summary>Texto da busca global (barra superior). Enter envia à página Descobrir.</summary>
    [ObservableProperty]
    private string _globalQueryText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    [NotifyPropertyChangedFor(nameof(SidebarLabelsVisible))]
    private bool _isNavExpanded = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowFailedOperationBadge))]
    private bool _operationsPanelExpanded = true;

    public string TitleBarText { get; } = "WinProvision Store";

    public string GlobalSearchPlaceholder =>
        IsHistorySelected ? "Pesquisar histórico de operações" : "Pesquisar pacotes";

    /// <summary>A busca global está sempre ativa: envia a consulta à página Descobrir (BLOCO-32c).</summary>
    public bool GlobalSearchEnabled { get; } = true;

    public bool IsDiscoverSelected => SelectedNav.Key == DiscoverKey;

    public bool IsUpdatesSelected => SelectedNav.Key == UpdatesKey;

    public bool IsInstalledSelected => SelectedNav.Key == InstalledKey;

    public bool IsBundlesSelected => SelectedNav.Key == BundlesKey;

    public bool IsProvisioningSelected => SelectedNav.Key == ProvisioningKey;

    public bool IsManagersSelected => SelectedNav.Key == ManagersKey;

    public bool IsLanSelected => SelectedNav.Key == LanKey;

    public bool IsLogsSelected => SelectedNav.Key == LogsKey;

    public bool IsSettingsSelected => SelectedNav.Key == SettingsKey;

    public bool IsHistorySelected => SelectedNav.Key == HistoryKey;

    /// <summary>Páginas ainda não portadas mostram o texto de planejamento no lugar do conteúdo.</summary>
    public bool IsPlaceholderSelected => !(IsDiscoverSelected || IsUpdatesSelected || IsInstalledSelected || IsBundlesSelected
        || IsProvisioningSelected || IsManagersSelected || IsLanSelected || IsLogsSelected || IsSettingsSelected
        || IsHistorySelected);

    /// <summary>Atualiza o badge da seção Atualizações com a quantidade de atualizações pendentes.</summary>
    public void SetUpdatesCount(int count) => NavItems.First(item => item.Key == UpdatesKey).BadgeCount = count;

    public int SidebarWidth => IsNavExpanded ? ExpandedSidebarWidth : RailSidebarWidth;

    public bool SidebarLabelsVisible => IsNavExpanded;

    public string CurrentPageTitle => SelectedNav.Title;

    public string CurrentPageNote =>
        $"Esta página é portada no {SelectedNav.PlannedBlock}. O shell, a navegação e a barra de operações já estão ligados ao motor.";

    public string OperationsHeaderText =>
        $"{Operations.Count(item => item.IsFinished)} de {Operations.Count} operações concluídas";

    public bool OperationsPanelVisible => Operations.Count > 0;

    public bool CanCancelAllOperations => Operations.Any(item => !item.IsFinished);

    /// <summary>Ponto de alerta no botão do painel recolhido quando há falha.</summary>
    public bool ShowFailedOperationBadge => !OperationsPanelExpanded && Operations.Any(item => item.IsFailed);

    /// <summary>Seleciona uma seção, vinda da barra lateral ou do menu "Mais".</summary>
    public void SelectNav(NavItem item) => SelectedNav = item;

    /// <summary>Enter na busca global: abre a página Descobrir e envia a consulta digitada.</summary>
    public void SubmitGlobalSearch()
    {
        if (_globalSearchTarget is null)
            return;

        SelectedNav = NavItems.First(item => item.Key == DiscoverKey);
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

    private static string Icon(string file) => $"avares://WinProvision.Gui/Assets/Icons/fluent/mcp/{file}";
}
