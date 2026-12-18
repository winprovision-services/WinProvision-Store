// Porte adaptado de UniGetUI.Avalonia.ViewModels.Pages.PackagesPageViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32a).
// Reescrito sobre PackageRow (contratos do WinProvision). A fonte de linhas é injetada pela página (BLOCO-32c),
// sem referência a Providers/*. Preferências persistidas e ícones remotos entram nos blocos de página (32b/32c).
using WinProvision.Orchestration;
using System.Globalization;
using System.Text;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Models;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Shared.ViewModels;

// CA1707: os nomes SearchMode_* e a classe seguem o contrato de binding do XAML portado do UniGetUI (BLOCO-32b).
[SuppressMessage("Naming", "CA1707", Justification = "Contrato de binding do XAML portado do UniGetUI.")]
public sealed partial class PackagesPageViewModel : ObservableObject, IDisposable
{
    public const string NameColumn = "Name";
    public const string IdColumn = "Id";
    public const string VersionColumn = "Version";
    public const string NewVersionColumn = "NewVersion";
    public const string SourceColumn = "Source";
    public const string InstallerHostColumn = "InstallerHost";
    public const string DownloadSizeColumn = "DownloadSize";
    public const string ReleaseDateColumn = "ReleaseDate";
    public const string PriceColumn = "Price";

    public const int RelevanceSortIndex = 9;

    private const string IconFolder = "avares://WinProvision.Gui/Assets/Icons/fluent/mcp/";

    private readonly Func<string, CancellationToken, Task<IReadOnlyList<PackageRow>>>? _loadRows;
    private readonly Func<string, CancellationToken, IAsyncEnumerable<IReadOnlyList<PackageRow>>>? _streamRows;
    private readonly List<PackageWrapper> _wrappedPackages = new();
    private readonly Dictionary<string, bool> _rememberedSourceSelection = new(StringComparer.Ordinal);
    private readonly HashSet<string> _expandedProviders = new(StringComparer.Ordinal);
    private readonly HashSet<string> _hiddenColumns = new(StringComparer.Ordinal);
    private readonly string _stillLoadingSubtitle;
    private readonly string _noPackagesSubtitleBase;
    private readonly bool _showsPrices;
    private CancellationTokenSource? _loadCts;
    private string _searchQuery = "";
    private bool _suppressSelectionRecompute;
    private bool _loadFailed;
    private readonly bool _showLastLoadTime;
    private DateTime _lastLoadTime = DateTime.Now;
    private double _trackedFilterPaneWidth = 220.0;
    private bool _filterPaneOverlaysContent;

    public PackagesPageViewModel(PackagesPageData data)
    {
        InitializeCommands();
        PageName = data.PageName ?? "";
        PageTitle = data.PageTitle ?? "";
        // IconName já traz o arquivo completo (ex.: "search_20_regular.svg"); sem ele, o ícone do cabeçalho não aparece.
        PageIconPath = ResolveIcon(data.IconName ?? "search_20_regular.svg");
        DisableFilterOnQueryChange = data.DisableFilterOnQueryChange;
        MegaQueryBoxEnabled = data.MegaQueryBlockEnabled;
        DisableReload = data.DisableReload;
        LoadsOnStart = !data.DisableAutomaticPackageLoadOnStart;
        RoleIsUpdateLike = data.RoleIsUpdateLike;
        SimilarSearchEnabled = !data.DisableSuggestedResultsRadio;
        _showsPrices = data.ShowsPrices;
        _loadRows = data.LoadRows;
        _showLastLoadTime = data.ShowLastLoadTime;
        _streamRows = data.StreamRows;
        if (_streamRows is not null)
        {
            _sortFieldIndex = RelevanceSortIndex;
            FilteredPackages.SortBy(ObservablePackageCollection.Sorter.Relevance);
        }
        NoPackagesImage = LoadAccessory(data.NoPackages_ImageName);
        LoadingImage = LoadAccessory(data.Loading_ImageName);
        NoPackagesText = Or(data.NoPackages_BackgroundText, Localizer.T("No packages found"));
        NoMatchesText = Or(data.NoMatches_BackgroundText, Localizer.T("No results match the criteria"));
        _noPackagesSubtitleBase = Or(data.NoPackages_SubtitleText_Base, Localizer.T("No packages found"));
        _stillLoadingSubtitle = Or(data.MainSubtitle_StillLoading, Localizer.T("Loading packages"));
        SearchBoxPlaceholder = Localizer.T("Search packages");

        AllPackagesChecked = data.PackagesAreCheckedByDefault;
        FilteredPackages.SelectionStateChanged += (_, _) =>
        {
            if (_suppressSelectionRecompute) return;
            AllPackagesChecked = FilteredPackages.GetSelectionState();
        };

        ReloadButtonVisible = !DisableReload;
        LoadColumnLayout();
        UpdateHeaderTexts();
        if (MegaQueryBoxEnabled)
        {
            MegaQueryVisible = true;
            BackgroundTextVisible = false;
        }
        UpdateFilteredState("");
    }

    // ─── Configuração estática (definida no construtor) ─────────────────────
    public string PageName { get; private set; }
    public bool MegaQueryBoxEnabled { get; private set; }
    public bool DisableFilterOnQueryChange { get; private set; }
    public bool DisableReload { get; private set; }
    public bool LoadsOnStart { get; private set; }
    public bool RoleIsUpdateLike { get; private set; }
    public bool SimilarSearchEnabled { get; private set; }
    public string NoPackagesText { get; set; }
    public string NoMatchesText { get; private set; }
    public string SearchBoxPlaceholder { get; private set; }

    // ─── Propriedades observáveis ─────────────────────────────────────────────
    [ObservableProperty] private string _pageTitle = "";
    [ObservableProperty] private string _pageIconPath = "";
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _subtitleDetail = "";
    [ObservableProperty] private string _subtitleAccessibleText = "";
    [ObservableProperty] private IReadOnlyList<SubtitleSegment> _subtitleSegments = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasParentPage))]
    [NotifyPropertyChangedFor(nameof(ParentPageLinkName))]
    private string _parentPageTitle = "";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _backgroundTextVisible;
    [ObservableProperty] private bool _loadingImageVisible;
    [ObservableProperty] private bool _noPackagesImageVisible;
    [ObservableProperty] private bool _noManagerReadyVisible;
    [ObservableProperty] private string _backgroundText = "";
    [ObservableProperty] private bool _sourcesPlaceholderVisible = true;
    [ObservableProperty] private bool _sourcesTreeVisible;
    [ObservableProperty] private bool _megaQueryVisible;
    [ObservableProperty] private string _megaQueryText = "";
    [ObservableProperty] private string _globalQueryText = "";
    [ObservableProperty] private bool _newVersionHeaderVisible;
    [ObservableProperty] private bool _nameColumnVisible = true;
    [ObservableProperty] private bool _idColumnVisible;
    [ObservableProperty] private bool _versionColumnVisible = true;
    [ObservableProperty] private bool _sourceColumnVisible = true;
    [ObservableProperty] private bool _installerHostColumnVisible;
    [ObservableProperty] private bool _downloadSizeColumnVisible;
    [ObservableProperty] private bool _releaseDateColumnVisible;
    [ObservableProperty] private bool _priceColumnVisible;
    [ObservableProperty] private bool _columnsFitToWindow = true;
    [ObservableProperty] private double _gridCardWidth = 275;
    [ObservableProperty] private double _iconCardWidth = 128;
    [ObservableProperty] private bool _reloadButtonVisible;
    [ObservableProperty] private string _reloadButtonTooltip = "";
    [ObservableProperty] private bool _isFilterPaneOpen = true;
    [ObservableProperty] private PackageViewMode _viewMode = PackageViewMode.List;
    [ObservableProperty] private int _sortFieldIndex;
    [ObservableProperty] private bool _sortAscending = true;
    [ObservableProperty] private bool _instantSearch = true;
    [ObservableProperty] private bool _upperLowerCase;
    [ObservableProperty] private bool _ignoreSpecialChars = true;
    [ObservableProperty] private SearchMode _searchMode = SearchMode.Both;
    [ObservableProperty] private bool? _allPackagesChecked;
    [ObservableProperty] private string _nameHeaderText = "";
    [ObservableProperty] private string _idHeaderText = "";
    [ObservableProperty] private string _versionHeaderText = "";
    [ObservableProperty] private string _newVersionHeaderText = "";
    [ObservableProperty] private string _sourceHeaderText = "";
    [ObservableProperty] private string _installerHostHeaderText = "";
    [ObservableProperty] private string _downloadSizeHeaderText = "";
    [ObservableProperty] private string _releaseDateHeaderText = "";
    [ObservableProperty] private string _priceHeaderText = "";

    /// <summary>Largura atual do painel de filtros; a página a sincroniza com o GridSplitter.</summary>
    public double TrackedFilterPaneWidth
    {
        get => _trackedFilterPaneWidth;
        set
        {
            if (Math.Abs(_trackedFilterPaneWidth - value) < 0.5) return;
            _trackedFilterPaneWidth = value;
            if (IsFilterPaneOpen) OnPropertyChanged(nameof(FilterPaneColumnWidth));
        }
    }

    public bool FilterPaneOverlaysContent
    {
        get => _filterPaneOverlaysContent;
        set
        {
            if (_filterPaneOverlaysContent == value) return;
            _filterPaneOverlaysContent = value;
            OnPropertyChanged(nameof(FilterPaneColumnWidth));
        }
    }

    public double FilterPaneColumnWidth =>
        IsFilterPaneOpen && !FilterPaneOverlaysContent ? _trackedFilterPaneWidth : 0.0;

    // ─── Coleções ─────────────────────────────────────────────────────────────
    public ObservablePackageCollection FilteredPackages { get; } = new();
    public AvaloniaList<SourceTreeNode> SourceNodes { get; } = new();
    public List<ToolbarEntry> ToolbarEntries { get; } = new();

    public string QueryBackup { get; set; } = "";

    // ─── Eventos ──────────────────────────────────────────────────────────────
    public event Action? PackageCountUpdated;
    public event Action? FocusListRequested;
    public event Action? FilteredPackagesRebuilding;
    public event Action? FilteredPackagesRebuilt;

    public string ParentPageLinkName => string.Format(CultureInfo.CurrentCulture, Localizer.T("Back to {0}"), ParentPageTitle);

    public bool HasParentPage => ParentPageTitle.Length > 0;

    /// <summary>Aceita o nome de um SVG de Icons/fluent/mcp ou um caminho avares completo.</summary>
    private static string ResolveIcon(string icon) =>
        icon.StartsWith("avares:", StringComparison.Ordinal) ? icon : IconFolder + icon;

    // ─── Barra de ferramentas ─────────────────────────────────────────────────
    /// <summary>Adiciona um botão de ação. <paramref name="iconFileName"/> é o SVG em Assets/Icons/fluent/mcp/.</summary>
    public Button AddToolbarButton(string iconFileName, string label, Action onClick, bool showLabel = true)
    {
        var icon = new SvgIcon
        {
            Path = ResolveIcon(iconFileName),
            Width = 20,
            Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        content.Children.Add(icon);
        if (showLabel)
        {
            var labelBlock = new TextBlock
            {
                Text = label,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
            };
            content.Children.Add(labelBlock);
        }

        var button = new Button
        {
            Height = 40,
            Padding = new Thickness(10, 4),
            CornerRadius = new CornerRadius(4),
            Content = content,
        };
        // Botão só com ícone: quadrado, na mesma medida dos demais.
        if (!showLabel)
        {
            button.Width = 40;
            button.Padding = default;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
        }
        ToolTip.SetTip(button, label);
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => onClick();
        ToolbarEntries.Add(new ToolbarEntry(button, iconFileName, label, onClick));
        return button;
    }

    public void AddToolbarEntry(ToolbarEntry entry, int index = -1)
    {
        if (index < 0 || index > ToolbarEntries.Count) ToolbarEntries.Add(entry);
        else ToolbarEntries.Insert(index, entry);
    }

    /// <summary>Adiciona um separador vertical à barra.</summary>
    public void AddToolbarSeparator(int index = -1)
    {
        var separator = new Separator
        {
            Width = 1,
            Height = 32,
            Margin = new Thickness(4, 4),
            Background = new SolidColorBrush(Color.FromArgb(80, 128, 128, 128)),
        };
        AutomationProperties.SetAccessibilityView(separator, AccessibilityView.Raw);
        AddToolbarEntry(new ToolbarEntry(separator, "", "", null), index);
    }

    // ─── Busca e filtro ───────────────────────────────────────────────────────
    partial void OnGlobalQueryTextChanged(string value)
    {
        _searchQuery = value;
        if (MegaQueryBoxEnabled)
        {
            MegaQueryText = value;
            MegaQueryVisible = string.IsNullOrEmpty(value);
            return;
        }
        if (!DisableFilterOnQueryChange && InstantSearch)
            FilterPackages();
    }

    public void ClearSearchQuery()
    {
        QueryBackup = "";
        if (string.IsNullOrEmpty(GlobalQueryText)) return;
        GlobalQueryText = "";
        if (!MegaQueryBoxEnabled) FilterPackages();
    }

    /// <summary>Envia a consulta à fonte de linhas (busca do servidor) e reaplica o filtro local.</summary>
    [RelayCommand]
    public void SubmitSearch()
    {
        string query = MegaQueryText.Trim();
        _searchQuery = GlobalQueryText = query;
        MegaQueryVisible = false;
        _ = ReloadAsync();
    }

    public void HandleSearchSubmitted() => SubmitSearch();

    public void FilterPackages()
    {
        var filter = BuildPackageFilter(out string query);
        var results = FilteredPackages.ApplyToList(_wrappedPackages.Where(filter));

        FilteredPackagesRebuilding?.Invoke();
        FilteredPackages.Clear();
        foreach (var wrapper in results) FilteredPackages.Add(wrapper);
        FilteredPackagesRebuilt?.Invoke();

        UpdateFilteredState(query);
    }

    partial void OnUpperLowerCaseChanged(bool value) => FilterPackages();

    partial void OnIgnoreSpecialCharsChanged(bool value) => FilterPackages();

    partial void OnSearchModeChanged(SearchMode value)
    {
        OnPropertyChanged(nameof(SearchMode_Both));
        OnPropertyChanged(nameof(SearchMode_Name));
        OnPropertyChanged(nameof(SearchMode_Id));
        OnPropertyChanged(nameof(SearchMode_Exact));
        OnPropertyChanged(nameof(SearchMode_Similar));
        FilterPackages();
    }

    // Um bool por modo, para RadioButton com TwoWay. Definir um deles como true troca SearchMode.
    public bool SearchMode_Both { get => SearchMode == SearchMode.Both; set { if (value) SearchMode = SearchMode.Both; } }
    public bool SearchMode_Name { get => SearchMode == SearchMode.Name; set { if (value) SearchMode = SearchMode.Name; } }
    public bool SearchMode_Id { get => SearchMode == SearchMode.Id; set { if (value) SearchMode = SearchMode.Id; } }
    public bool SearchMode_Exact { get => SearchMode == SearchMode.Exact; set { if (value) SearchMode = SearchMode.Exact; } }
    public bool SearchMode_Similar { get => SearchMode == SearchMode.Similar; set { if (value) SearchMode = SearchMode.Similar; } }

    private Func<PackageWrapper, bool> BuildPackageFilter(out string query)
    {
        string normalizedQuery = Normalize(_searchQuery, UpperLowerCase, IgnoreSpecialChars);
        query = normalizedQuery;
        bool Contains(string text) => Normalize(text, UpperLowerCase, IgnoreSpecialChars)
            .Contains(normalizedQuery, StringComparison.Ordinal);
        bool Equal(string text) => Normalize(text, UpperLowerCase, IgnoreSpecialChars) == normalizedQuery;

        Func<PackageRow, bool> matches = normalizedQuery.Length == 0 ? _ => true : SearchMode switch
        {
            SearchMode.Name => row => Contains(row.Name),
            SearchMode.Id => row => Contains(row.Id),
            SearchMode.Exact => row => Equal(row.Name) || Equal(row.Id),
            SearchMode.Similar => _ => true,
            _ => row => Contains(row.Name) || Contains(row.Id),
        };

        var selectedSources = SelectedSourceKeys();
        bool hasTree = SourceNodes.Count > 0;

        return wrapper => matches(wrapper.Package)
            && (!hasTree || selectedSources.Contains(wrapper.Package.Source.ProviderId + "|" + wrapper.Package.Source.Name));
    }

    private static string Normalize(string text, bool keepCase, bool ignoreSpecial)
    {
        string result = keepCase ? text : text.ToLowerInvariant();
        if (!ignoreSpecial) return result;
        var builder = new StringBuilder(result.Length);
        foreach (char c in result)
            if (char.IsLetterOrDigit(c)) builder.Append(c);
        return builder.ToString();
    }

    private void UpdateFilteredState(string query)
    {
        UpdateSubtitle();
        PackageCountUpdated?.Invoke();

        if (IsLoading && FilteredPackages.Count == 0)
        {
            BackgroundText = _stillLoadingSubtitle;
            BackgroundTextVisible = true;
            LoadingImageVisible = true;
            NoPackagesImageVisible = false;
            NoManagerReadyVisible = false;
        }
        else if (FilteredPackages.Count == 0)
        {
            bool noQuery = string.IsNullOrWhiteSpace(query);
            BackgroundText = _loadFailed
                ? Localizer.T("Could not load packages")
                : noQuery ? NoPackagesText : NoMatchesText;
            BackgroundTextVisible = !MegaQueryBoxEnabled || !noQuery || !MegaQueryVisible;
            LoadingImageVisible = false;
            NoPackagesImageVisible = noQuery && !_loadFailed && NoPackagesImage is not null;
            NoManagerReadyVisible = false;
        }
        else
        {
            BackgroundTextVisible = false;
            LoadingImageVisible = false;
            NoPackagesImageVisible = false;
            NoManagerReadyVisible = false;
        }
    }

    // ─── Carregamento ─────────────────────────────────────────────────────────
    /// <summary>Consulta a fonte de linhas. Uma nova chamada cancela a anterior.</summary>
    public async Task ReloadAsync()
    {
        if (_loadRows is null && _streamRows is null) return;

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = _loadCts = new CancellationTokenSource();

        IsLoading = true;
        _loadFailed = false;
        UpdateFilteredState(_searchQuery);
        try
        {
            if (_streamRows is not null)
            {
                // As linhas da busca anterior saem já, para não se misturarem com a chegada em partes.
                ReplaceRows([]);
                await foreach (var partial in _streamRows(_searchQuery, cts.Token))
                {
                    if (cts.IsCancellationRequested) return;
                    ReplaceRows(partial);
                }
            }
            else
            {
                var rows = await _loadRows!(_searchQuery, cts.Token);
                if (cts.IsCancellationRequested) return;
                ReplaceRows(rows);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return;
        }
        catch (Exception)
        {
            _loadFailed = true;
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts))
            {
                IsLoading = false;
                _lastLoadTime = DateTime.Now;
                ReloadButtonTooltip = string.Format(CultureInfo.CurrentCulture, Localizer.T("Last check: {0}"), _lastLoadTime.ToString(CultureInfo.CurrentCulture));
                FilterPackages();
            }
        }
    }

    /// <summary>Marcação padrão das linhas novas; nulo usa o estado de "marcar todos" da página.</summary>
    public Func<bool>? DefaultChecked { get; set; }

    public void TriggerReload() => _ = ReloadAsync();

    /// <summary>
    /// Tira as linhas da lista na hora (como o UniGetUI faz após uma atualização bem-sucedida), sem esperar
    /// a nova verificação do índice. Devolve quantas linhas saíram.
    /// </summary>
    public int RemoveRows(IEnumerable<PackageRow> rows)
    {
        var keys = rows.Select(row => row.RowKey).ToHashSet(StringComparer.Ordinal);
        int removed = _wrappedPackages.RemoveAll(w => keys.Contains(w.Package.RowKey));
        if (removed > 0)
        {
            RebuildSourceTree();
            FilterPackages();
        }

        return removed;
    }

    /// <summary>Recarrega ao abrir a página, caso ainda não exista nenhuma lista carregada.</summary>
    public void ReloadIfManagerBecameReady()
    {
        if (LoadsOnStart && _wrappedPackages.Count == 0 && !IsLoading)
            _ = ReloadAsync();
    }

    /// <summary>Substitui as linhas. Seleções já feitas são mantidas pela chave da linha.</summary>
    public void ReplaceRows(IEnumerable<PackageRow> rows)
    {
        var previouslyChecked = _wrappedPackages
            .Where(w => w.IsChecked)
            .Select(w => w.Package.RowKey)
            .ToHashSet(StringComparer.Ordinal);
        bool defaultChecked = DefaultChecked?.Invoke() ?? AllPackagesChecked == true;
        // Só as linhas novas recebem a marcação padrão: o que o usuário desmarcou continua desmarcado.
        var known = _wrappedPackages.Select(w => w.Package.RowKey).ToHashSet(StringComparer.Ordinal);

        _wrappedPackages.Clear();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (!seen.Add(row.RowKey)) continue;
            _wrappedPackages.Add(new PackageWrapper(row)
            {
                IsChecked = previouslyChecked.Contains(row.RowKey) || (defaultChecked && !known.Contains(row.RowKey)),
            });
        }

        RebuildSourceTree();
        FilterPackages();
    }

    // ─── Ordenação ────────────────────────────────────────────────────────────
    public string SortFieldName => SortFieldIndex switch
    {
        1 => Localizer.T("ID"),
        2 => Localizer.T("Version"),
        3 => Localizer.T("New version"),
        4 => Localizer.T("Source"),
        5 => Localizer.T("Download size"),
        6 => Localizer.T("Release date"),
        7 => Localizer.T("Installer host"),
        8 => Localizer.T("Price"),
        RelevanceSortIndex => Localizer.T("Relevance"),
        _ => Localizer.T("Name"),
    };

    public static ObservablePackageCollection.Sorter SorterForIndex(int index) => index switch
    {
        1 => ObservablePackageCollection.Sorter.Id,
        2 => ObservablePackageCollection.Sorter.Version,
        3 => ObservablePackageCollection.Sorter.NewVersion,
        4 => ObservablePackageCollection.Sorter.Source,
        5 => ObservablePackageCollection.Sorter.DownloadSize,
        6 => ObservablePackageCollection.Sorter.ReleaseDate,
        7 => ObservablePackageCollection.Sorter.InstallerHost,
        8 => ObservablePackageCollection.Sorter.Price,
        RelevanceSortIndex => ObservablePackageCollection.Sorter.Relevance,
        _ => ObservablePackageCollection.Sorter.Name,
    };

    public static int? SortIndexForColumn(string? column) => column switch
    {
        NameColumn => 0,
        IdColumn => 1,
        VersionColumn => 2,
        NewVersionColumn => 3,
        SourceColumn => 4,
        DownloadSizeColumn => 5,
        ReleaseDateColumn => 6,
        InstallerHostColumn => 7,
        PriceColumn => 8,
        _ => null,
    };

    public void ToggleSort(int index)
    {
        if (SortFieldIndex == index)
        {
            SortAscending = !SortAscending;
            return;
        }
        SortAscending = true;
        SortFieldIndex = index;
    }

    partial void OnSortFieldIndexChanged(int value)
    {
        FilteredPackages.SortBy(SorterForIndex(value));
        OnPropertyChanged(nameof(SortFieldName));
        FilterPackages();
    }

    partial void OnSortAscendingChanged(bool value)
    {
        FilteredPackages.SetSortDirection(value);
        FilterPackages();
    }

    // ─── Colunas ──────────────────────────────────────────────────────────────
    /// <summary>Recalcula a visibilidade das colunas a partir das preferências em memória.</summary>
    public void LoadColumnLayout()
    {
        NameColumnVisible = !_hiddenColumns.Contains(NameColumn);
        IdColumnVisible = !_hiddenColumns.Contains(IdColumn);
        VersionColumnVisible = !_hiddenColumns.Contains(VersionColumn);
        NewVersionHeaderVisible = RoleIsUpdateLike && !_hiddenColumns.Contains(NewVersionColumn);
        SourceColumnVisible = !_hiddenColumns.Contains(SourceColumn);
        PriceColumnVisible = PriceColumnAvailable && !_hiddenColumns.Contains(PriceColumn);
        if (!IdColumnVisible && !VersionColumnVisible && !NewVersionHeaderVisible && !SourceColumnVisible && !PriceColumnVisible)
            NameColumnVisible = true;
    }

    public void SetColumnVisible(string column, bool visible)
    {
        if (visible) _hiddenColumns.Remove(column);
        else _hiddenColumns.Add(column);
        LoadColumnLayout();
    }

    /// <summary>Preço só aparece em páginas que o declaram (<c>ShowsPrices</c>).</summary>
    public bool PriceColumnAvailable => _showsPrices;

    /// <summary>Todas as colunas opcionais aparecem no menu; a visibilidade de cada uma é controlada separadamente.</summary>
    public static bool OptionalColumnsAvailable => true;

    // ─── Seleção ──────────────────────────────────────────────────────────────
    partial void OnAllPackagesCheckedChanged(bool? value)
    {
        _suppressSelectionRecompute = true;
        try
        {
            if (value == true) FilteredPackages.SelectAll();
            else if (value == false) FilteredPackages.ClearSelection();
        }
        finally
        {
            _suppressSelectionRecompute = false;
        }
    }

    public void ToggleSelectAll() => AllPackagesChecked = AllPackagesChecked != true;

    public void RequestFocusList() => FocusListRequested?.Invoke();

    // ─── Árvore de fontes ─────────────────────────────────────────────────────
    /// <summary>Monta a árvore gerenciador → fonte a partir das linhas carregadas e preserva a seleção anterior.</summary>
    private void RebuildSourceTree()
    {
        foreach (var provider in SourceNodes)
        {
            provider.PropertyChanged -= OnSourceNodeChanged;
            if (provider.HasChildren && provider.SelectionKey is { } providerKey)
            {
                if (provider.IsExpanded) _expandedProviders.Add(providerKey);
                else _expandedProviders.Remove(providerKey);
            }
            foreach (var source in provider.Children)
            {
                // A seleção só é lembrada quando o usuário a muda (OnSourceNodeChanged): o padrão automático
                // (ex.: WinGet msstore desmarcado) não pode virar escolha do usuário a cada reconstrução.
                source.PropertyChanged -= OnSourceNodeChanged;
            }
        }
        SourceNodes.Clear();

        var groups = _wrappedPackages
            .Select(w => w.Package.Source)
            .GroupBy(s => s.ProviderId, StringComparer.Ordinal)
            .OrderBy(g => g.Key, ProviderOrder.Instance)
            .ToList();

        // Como no UniGetUI: o mesmo app da Store vem do store.exe e da fonte msstore do WinGet (mesmo ID).
        // Havendo resultados do provedor Microsoft Store, a fonte msstore do WinGet começa desmarcada; o usuário pode marcá-la.
        bool storeProviderPresent = groups.Any(g => g.Key == ProviderIds.MicrosoftStore);
        bool DefaultSelected(string providerId, string sourceName) =>
            !(storeProviderPresent && providerId == ProviderIds.WinGet
              && string.Equals(sourceName, "msstore", StringComparison.OrdinalIgnoreCase));

        foreach (var group in groups)
        {
            var sourceNames = group.Select(s => s.Name).Distinct(StringComparer.Ordinal)
                .OrderBy(n => n, StringComparer.Ordinal).ToList();
            // Um provedor cuja única fonte tem o mesmo nome dele (ex.: chocolatey/chocolatey) vira um item só:
            // o próprio nó do provedor é o filtro, sem repetir o nome como subitem.
            if (sourceNames.Count == 1 && sourceNames[0] == group.Key)
            {
                string leafKey = group.Key + "|" + sourceNames[0];
                var leaf = new SourceTreeNode
                {
                    PackageName = ProviderDisplayNames.For(group.Key),
                    ProviderId = group.Key,
                    Source = sourceNames[0],
                    SelectionKey = leafKey,
                    IsSelected = _rememberedSourceSelection.TryGetValue(leafKey, out bool rememberedLeaf) ? rememberedLeaf : DefaultSelected(group.Key, sourceNames[0]),
                };
                leaf.PropertyChanged += OnSourceNodeChanged;
                SourceNodes.Add(leaf);
                continue;
            }

            var providerNode = new SourceTreeNode
            {
                PackageName = ProviderDisplayNames.For(group.Key),
                ProviderId = group.Key,
                SelectionKey = "provider:" + group.Key,
                IsExpanded = _expandedProviders.Contains("provider:" + group.Key),
            };
            foreach (var sourceName in sourceNames)
            {
                string key = group.Key + "|" + sourceName;
                var sourceNode = new SourceTreeNode
                {
                    PackageName = sourceName,
                    Source = sourceName,
                    SelectionKey = key,
                    IsSelected = _rememberedSourceSelection.TryGetValue(key, out bool remembered) ? remembered : DefaultSelected(group.Key, sourceName),
                };
                sourceNode.PropertyChanged += OnSourceNodeChanged;
                providerNode.Children.Add(sourceNode);
            }
            // Como no UniGetUI: o gerenciador fica marcado se ao menos uma fonte estiver marcada (ex.: WinGet com msstore desmarcada).
            providerNode.IsSelected = providerNode.Children.Any(c => c.IsSelected);
            providerNode.PropertyChanged += OnSourceNodeChanged;
            SourceNodes.Add(providerNode);
        }

        SourcesTreeVisible = SourceNodes.Count > 0;
        SourcesPlaceholderVisible = !SourcesTreeVisible;
    }

    private void OnSourceNodeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SourceTreeNode.IsSelected) || sender is not SourceTreeNode node) return;
        if (node.SelectionKey is { } key && !key.StartsWith("provider:", StringComparison.Ordinal))
            _rememberedSourceSelection[key] = node.IsSelected;
        FilterPackages();
    }

    /// <summary>Seleciona ou limpa um gerenciador inteiro (todas as fontes dele).</summary>
    public void SetSourceNodeSelected(SourceTreeNode node, bool selected)
    {
        node.IsSelected = selected;
        foreach (var child in node.Children) child.IsSelected = selected;
        FilterPackages();
    }

    public void SelectAllSources()
    {
        foreach (var provider in SourceNodes) SetSourceNodeSelected(provider, true);
    }

    public void ClearSourceSelection()
    {
        foreach (var provider in SourceNodes) SetSourceNodeSelected(provider, false);
    }

    private HashSet<string> SelectedSourceKeys()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var provider in SourceNodes)
        {
            // Provedor de fonte única: o próprio nó é a fonte.
            if (provider.Children.Count == 0)
            {
                if (provider.IsSelected && provider.SelectionKey is { } leafKey && !leafKey.StartsWith("provider:", StringComparison.Ordinal))
                    keys.Add(leafKey);
                continue;
            }
            foreach (var source in provider.Children)
                if (source.IsSelected && source.SelectionKey is { } key) keys.Add(key);
        }
        return keys;
    }

    // ─── Subtítulo e contadores ───────────────────────────────────────────────
    public void UpdateSubtitle()
    {
        int visible = FilteredPackages.Count;
        int total = _wrappedPackages.Count;
        int selected = FilteredPackages.GetCheckedPackages().Count;

        // Mesma frase do UniGetUI: total encontrado, quantos passam nos filtros e quantos estão selecionados.
        string text = IsLoading
            ? _stillLoadingSubtitle
            : total == 0
                ? _noPackagesSubtitleBase
                : string.Format(CultureInfo.CurrentCulture, Localizer.T("{0} packages were found, of which {1} match the applied filters."), total, visible)
                  + " " + string.Format(CultureInfo.CurrentCulture, Localizer.T("({0} selected)"), selected);

        SetSubtitle(text, total, visible, selected);
        SubtitleDetail = _showLastLoadTime && !IsLoading
            ? " " + string.Format(CultureInfo.CurrentCulture, Localizer.T("(Last check: {0})"), _lastLoadTime.ToString("g", CultureInfo.CurrentCulture))
            : "";
        SubtitleAccessibleText = text + SubtitleDetail;
    }

    public void UpdatePackageCount() => UpdateSubtitle();

    /// <summary>Separa o subtítulo nos números, para que a página os destaque.</summary>
    private void SetSubtitle(string text, params int[] values)
    {
        var segments = new List<SubtitleSegment>();
        if (values.Length > 0)
        {
            string alternatives = string.Join('|', values
                .Select(v => v.ToString(CultureInfo.CurrentCulture))
                .Distinct()
                .OrderByDescending(v => v.Length)
                .Select(Regex.Escape));
            int last = 0;
            foreach (Match match in Regex.Matches(text, $@"(?<!\d)(?:{alternatives})(?!\d)"))
            {
                if (match.Index > last) segments.Add(new SubtitleSegment(text[last..match.Index], false));
                segments.Add(new SubtitleSegment(match.Value, true));
                last = match.Index + match.Length;
            }
            if (last < text.Length) segments.Add(new SubtitleSegment(text[last..], false));
        }
        else
        {
            segments.Add(new SubtitleSegment(text, false));
        }

        SubtitleSegments = segments;
        Subtitle = text;
    }

    public void UpdateHeaderTexts()
    {
        NameHeaderText = Localizer.T("Package name");
        IdHeaderText = Localizer.T("Package ID");
        VersionHeaderText = Localizer.T("Version");
        NewVersionHeaderText = Localizer.T("New version");
        SourceHeaderText = Localizer.T("Origin");
        InstallerHostHeaderText = Localizer.T("Installer host");
        DownloadSizeHeaderText = Localizer.T("Download size");
        ReleaseDateHeaderText = Localizer.T("Release date");
        PriceHeaderText = Localizer.T("Price");
    }

    partial void OnIsFilterPaneOpenChanged(bool value) => OnPropertyChanged(nameof(FilterPaneColumnWidth));

    // ─── Modos de visualização (lista, grade, ícones) ─────────────────────────
    public bool IsListViewMode => ViewMode == PackageViewMode.List;
    public bool IsGridViewMode => ViewMode == PackageViewMode.Grid;
    public bool IsIconsViewMode => ViewMode == PackageViewMode.Icons;

    /// <summary>Índice do seletor de modo (0 = lista, 1 = grade, 2 = ícones).</summary>
    public int ViewModeIndex
    {
        get => (int)ViewMode;
        set => ViewMode = (PackageViewMode)value;
    }

    partial void OnViewModeChanged(PackageViewMode value)
    {
        OnPropertyChanged(nameof(IsListViewMode));
        OnPropertyChanged(nameof(IsGridViewMode));
        OnPropertyChanged(nameof(IsIconsViewMode));
        OnPropertyChanged(nameof(ViewModeIndex));
    }

    // ─── Imagens de estado (carregando / sem pacotes) ─────────────────────────
    // Artes PNG em Assets/Acessorios; páginas sem arte configurada ficam nulas e só o texto aparece.
    [ObservableProperty] private IImage? _loadingImage;
    [ObservableProperty] private IImage? _noPackagesImage;

    private static Avalonia.Media.Imaging.Bitmap? LoadAccessory(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        try
        {
            using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://WinProvision.Gui/Assets/Acessorios/" + fileName));
            return new Avalonia.Media.Imaging.Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or FileNotFoundException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    // ─── Comandos do XAML (menus de ordenação, fontes e cabeçalho) ────────────
    private void SetSortField(int index) => SortFieldIndex = index;

    public bool RelevanceSortAvailable => _streamRows is not null;

    public RelayCommand SortByRelevanceCommand { get; private set; } = null!;
    public RelayCommand SortByNameCommand { get; private set; } = null!;
    public RelayCommand SortByIdCommand { get; private set; } = null!;
    public RelayCommand SortByVersionCommand { get; private set; } = null!;
    public RelayCommand SortByNewVersionCommand { get; private set; } = null!;
    public RelayCommand SortBySourceCommand { get; private set; } = null!;
    public RelayCommand SortByDownloadSizeCommand { get; private set; } = null!;
    public RelayCommand SortByReleaseDateCommand { get; private set; } = null!;
    public RelayCommand SortByInstallerHostCommand { get; private set; } = null!;
    public RelayCommand SortByPriceCommand { get; private set; } = null!;
    public RelayCommand SetSortAscendingCommand { get; private set; } = null!;
    public RelayCommand SetSortDescendingCommand { get; private set; } = null!;
    public RelayCommand SelectAllSources_CmdCommand { get; private set; } = null!;
    public RelayCommand ClearSourceSelection_CmdCommand { get; private set; } = null!;

    /// <summary>Disparado pelo botão "voltar" do cabeçalho; a janela decide para onde voltar.</summary>
    public event Action? ParentPageRequested;

    /// <summary>Disparado pelo link "abrir configurações do gerenciador"; a janela decide o destino.</summary>
    public event Action? ManagerSettingsRequested;

    public RelayCommand GoToParentPageCommand { get; private set; } = null!;
    public RelayCommand OpenManagerSettingsCommand { get; private set; } = null!;

    private void InitializeCommands()
    {
        SortByRelevanceCommand = new(() => SetSortField(RelevanceSortIndex));
        SortByNameCommand = new(() => SetSortField(0));
        SortByIdCommand = new(() => SetSortField(1));
        SortByVersionCommand = new(() => SetSortField(2));
        SortByNewVersionCommand = new(() => SetSortField(3));
        SortBySourceCommand = new(() => SetSortField(4));
        SortByDownloadSizeCommand = new(() => SetSortField(5));
        SortByReleaseDateCommand = new(() => SetSortField(6));
        SortByInstallerHostCommand = new(() => SetSortField(7));
        SortByPriceCommand = new(() => SetSortField(8));
        SetSortAscendingCommand = new(() => SortAscending = true);
        SetSortDescendingCommand = new(() => SortAscending = false);
        SelectAllSources_CmdCommand = new(SelectAllSources);
        ClearSourceSelection_CmdCommand = new(ClearSourceSelection);
        GoToParentPageCommand = new(() => ParentPageRequested?.Invoke());
        OpenManagerSettingsCommand = new(() => ManagerSettingsRequested?.Invoke());
    }

    private static string Or(string? value, string fallback) =>
        string.IsNullOrEmpty(value) ? fallback : value;

    public void Dispose()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
    }
}
