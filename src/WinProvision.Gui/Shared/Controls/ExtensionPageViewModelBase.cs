using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Gui.Shared.Search;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>Um cartão da lista do <see cref="ExtensionPageShell"/>.</summary>
public partial class ExtensionItemViewModel : ObservableObject
{
    /// <summary>Selo neutro (nem instalado nem marcado).</summary>
    [ObservableProperty] private bool _isNotChosen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private StatusBadgeSeverity _statusTone;
    [ObservableProperty] private bool _showSelection;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _showProgress;
    [ObservableProperty] private bool _isIndeterminate = true;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _actionLabel = "";
    [ObservableProperty] private ICommand? _itemActionCommand;
    [ObservableProperty] private string _actionIcon = "";

    /// <summary>Caminho avares:// do ícone Fluent.</summary>
    public string Icon { get; init; } = "";

    /// <summary>Quando definido, o cartão usa o <c>ProviderIcon</c> no lugar de <see cref="Icon"/>.</summary>
    public string? ProviderIconId { get; init; }

    public bool HasProviderIcon => ProviderIconId is not null;

    /// <summary>Objeto do domínio que o cartão representa.</summary>
    public object? Source { get; init; }

    public bool HasStatus => StatusText.Length > 0;

    public bool HasAction => ActionLabel.Length > 0;

    public bool HasActionIcon => ActionIcon.Length > 0;

    partial void OnActionIconChanged(string value) => OnPropertyChanged(nameof(HasActionIcon));

    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(HasStatus));

    partial void OnActionLabelChanged(string value) => OnPropertyChanged(nameof(HasAction));
}

/// <summary>Botão do cabeçalho ou item do menu da engrenagem.</summary>
public sealed partial class ExtensionAction(string label, ICommand command, bool IsPrimary = false, string icon = "") : ObservableObject
{
    [ObservableProperty] private string _label = label;
    [ObservableProperty] private bool _isVisible = true;

    public ICommand Command { get; } = command;

    public bool IsPrimary { get; } = IsPrimary;

    public string Icon { get; } = icon;

    public bool HasIcon => Icon.Length > 0;
}

/// <summary>Pill de filtro; sem predicado, mostra tudo.</summary>
public sealed partial class ExtensionFilterTab(string label, Func<ExtensionItemViewModel, bool>? predicate = null) : ObservableObject
{
    [ObservableProperty] private bool _isSelected;

    public string Label { get; } = label;

    public bool Matches(ExtensionItemViewModel item) => predicate?.Invoke(item) ?? true;
}

/// <summary>Estado comum das páginas de extensão: cabeçalho, resumo, filtros, busca e cartões.</summary>
public abstract partial class ExtensionPageViewModelBase : ObservableObject
{
    public const string IconRoot = "avares://WinProvision.Gui/Assets/";

    private IReadOnlyList<ExtensionItemViewModel> _items = [];
    private ExtensionFilterTab? _filter;
    private ISearchBoxPage? _search;
    private string _query = "";

    protected ExtensionPageViewModelBase()
    {
        BackCommand = new RelayCommand(() => GoBack?.Invoke());
        SettingsCommand = new RelayCommand(() => OpenSettings?.Invoke());
        SelectFilterCommand = new RelayCommand<ExtensionFilterTab>(SelectFilter);
    }

    public string Title { get; protected init; } = "";

    protected string SearchPlaceholder { get; init; } = Localizer.T("Search");

    public ObservableCollection<ExtensionItemViewModel> VisibleItems { get; } = [];

    public ObservableCollection<ExtensionFilterTab> Filters { get; } = [];

    public ObservableCollection<ExtensionAction> Actions { get; } = [];

    /// <summary>Itens do menu da engrenagem; vazio faz a engrenagem abrir direto as configurações.</summary>
    public List<ExtensionAction> MenuActions { get; } = [];

    public IRelayCommand BackCommand { get; }

    public IRelayCommand SettingsCommand { get; }

    public IRelayCommand<ExtensionFilterTab> SelectFilterCommand { get; }

    /// <summary>Ligados pela composição da janela.</summary>
    public Action? GoBack { get; set; }

    public Action? OpenSettings { get; set; }

    public ISearchBoxPage Search => _search ??= new PageSearch(SearchPlaceholder, query =>
    {
        _query = query;
        ApplyFilter();
    });

    [ObservableProperty] private string _statusMessage = "";

    /// <summary>Segunda linha do resumo.</summary>
    [ObservableProperty] private string _detail = "";

    [ObservableProperty] private bool _isBusy;

    /// <summary>Cartão em foco na lista.</summary>
    [ObservableProperty] private ExtensionItemViewModel? _current;

    public int FilterIndex => _filter is null ? 0 : Filters.IndexOf(_filter);

    partial void OnIsBusyChanged(bool value) => OnBusyChanged(value);

    partial void OnCurrentChanged(ExtensionItemViewModel? value)
    {
        if (value is not null)
            OnCurrentSelected(value);
    }

    protected virtual void OnBusyChanged(bool value) { }

    protected virtual void OnCurrentSelected(ExtensionItemViewModel item) { }

    protected virtual void OnFilterChanged() { }

    protected void AddFilters(params ExtensionFilterTab[] tabs)
    {
        foreach (var tab in tabs)
            Filters.Add(tab);
        _filter = Filters.FirstOrDefault();
        if (_filter is not null)
            _filter.IsSelected = true;
    }

    public void SelectFilter(ExtensionFilterTab? tab)
    {
        if (tab is null)
            return;

        _filter = tab;
        // Reatribui mesmo se já marcado: o clique no ToggleButton desmarca a pill.
        foreach (var other in Filters)
        {
            other.IsSelected = false;
            other.IsSelected = other == tab;
        }

        OnFilterChanged();
        ApplyFilter();
    }

    protected void SetItems(IEnumerable<ExtensionItemViewModel> items)
    {
        _items = [.. items];
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var next = _items.Where(item => (_filter?.Matches(item) ?? true)
            && ViewSearch.Matches($"{item.Title} {item.Subtitle}", _query)).ToList();
        if (next.SequenceEqual(VisibleItems))
            return;

        VisibleItems.Clear();
        foreach (var item in next)
            VisibleItems.Add(item);
    }
}
