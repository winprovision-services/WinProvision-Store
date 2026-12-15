// Porte adaptado de UniGetUI.Avalonia.ViewModels.MainWindowViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// Nesta etapa o shell é ligado ao WinProvision.Next: navegação, estado da barra lateral e barra de operações
// (histórico do MultiProviderOrchestrator). O conteúdo de cada página entra nos blocos 32 a 36.
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shell;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private const int MaxVisibleOperations = 50;
    private const int ExpandedSidebarWidth = 250;
    private const int RailSidebarWidth = 64;

    private readonly MultiProviderOrchestrator _orchestrator;

    public MainWindowViewModel(MultiProviderOrchestrator orchestrator)
    {
        _orchestrator = orchestrator;
        NavItems = new ObservableCollection<NavItem>(
        [
            new NavItem("Discover", "Descobrir", Icon("search_20_regular.svg"), "BLOCO-32"),
            new NavItem("Updates", "Atualizações", Icon("arrow_sync_20_regular.svg"), "BLOCO-33"),
            new NavItem("Installed", "Instalados", Icon("apps_20_regular.svg"), "BLOCO-33"),
            new NavItem("Bundles", "Coleções", Icon("collections_20_regular.svg"), "BLOCO-34"),
            new NavItem("Provisioning", "Provisionamento", Icon("document_20_regular.svg"), "BLOCO-35"),
            new NavItem("Managers", "Gerenciadores", Icon("archive_multiple_20_regular.svg"), "BLOCO-35"),
            new NavItem("Lan", "LAN", Icon("globe_20_regular.svg"), "BLOCO-35"),
            new NavItem("Logs", "Logs", Icon("document_search_20_regular.svg"), "BLOCO-35"),
            new NavItem("Settings", "Configurações", Icon("settings_20_regular.svg"), "BLOCO-36"),
        ]);
        _selectedNav = NavItems[0];
        Operations = new ObservableCollection<OperationItemViewModel>();
        RefreshOperations();
    }

    public ObservableCollection<NavItem> NavItems { get; }

    public ObservableCollection<OperationItemViewModel> Operations { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPageTitle))]
    [NotifyPropertyChangedFor(nameof(CurrentPageNote))]
    private NavItem _selectedNav;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    [NotifyPropertyChangedFor(nameof(SidebarLabelsVisible))]
    private bool _isNavExpanded = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OperationsHeaderText))]
    private bool _operationsPanelExpanded = true;

    public string TitleBarText { get; } = "WinProvision Store";

    public string GlobalSearchPlaceholder { get; } = "Pesquisar pacotes";

    /// <summary>A busca global fica desativada até a página Descobrir consumir a consulta (BLOCO-32).</summary>
    public bool GlobalSearchEnabled { get; }

    public int SidebarWidth => IsNavExpanded ? ExpandedSidebarWidth : RailSidebarWidth;

    public bool SidebarLabelsVisible => IsNavExpanded;

    public string CurrentPageTitle => SelectedNav.Title;

    public string CurrentPageNote =>
        $"Esta página é portada no {SelectedNav.PlannedBlock}. O shell, a navegação e a barra de operações já estão ligados ao motor.";

    public string OperationsHeaderText => Operations.Count switch
    {
        0 => "Nenhuma operação registrada",
        1 => "1 operação",
        _ => $"{Operations.Count} operações",
    };

    public bool OperationsPanelHasItems => Operations.Count > 0;

    [RelayCommand]
    private void ToggleSidebar() => IsNavExpanded = !IsNavExpanded;

    [RelayCommand]
    private void ToggleOperationsPanel() => OperationsPanelExpanded = !OperationsPanelExpanded;

    /// <summary>Reconstrói a barra de operações a partir do histórico do orquestrador (mais recentes primeiro).</summary>
    public void RefreshOperations()
    {
        Operations.Clear();
        foreach (var entry in _orchestrator.History.Snapshot().Reverse().Take(MaxVisibleOperations))
            Operations.Add(new OperationItemViewModel(entry));

        OnPropertyChanged(nameof(OperationsHeaderText));
        OnPropertyChanged(nameof(OperationsPanelHasItems));
    }

    private static string Icon(string file) => $"avares://WinProvision.Gui/Assets/Icons/fluent/mcp/{file}";
}
