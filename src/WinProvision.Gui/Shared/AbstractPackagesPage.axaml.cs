// Port adaptado de UniGetUI.Avalonia (MIT) — Copyright (c) 2025 Martí Climent.
// Removidos: MainWindow, persistência (Settings), exportação CSV, copiar link e registro de logs
// (ficam para os blocos 32c/33). Ver THIRD-PARTY-NOTICES.md.
using System.ComponentModel;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Extensions;
using WinProvision.Gui.Shared.MarkupExtensions;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;

namespace WinProvision.Gui.Shared;

public abstract partial class AbstractPackagesPage : UserControl,
    IKeyboardShortcutListener, IEnterLeaveListener, ISearchBoxPage
{
    private const string IconFolder = "avares://WinProvision.Gui/Assets/Icons/fluent/mcp/";

    public PackagesPageViewModel ViewModel => (PackagesPageViewModel)DataContext!;

    private readonly ContextMenu? _contextMenu;
    private readonly MenuFlyout _toolbarOverflowFlyout = new();
    private readonly SplineEasing _fluentEntranceEasing = new(0.1, 0.9, 0.2, 1.0);
    private static readonly TimeSpan FilterAnimationDuration = TimeSpan.FromMilliseconds(300);
    private double _savedFilterPaneWidth = 220;
    private bool _isOverlayMode;
    private IDisposable? _inlineSidePanelBgBinding;
    private CancellationTokenSource? _inlineFilterPaneAnimCts;
    private CancellationTokenSource? _overlayFilterPaneAnimCts;
    private double? _overlayRestingOffsetX;

    protected AbstractPackagesPage(PackagesPageData data, Action<PackagesPageViewModel>? configureToolbar = null)
    {
        // InitializeComponent antes do DataContext: o binding do SvgIcon não deve carregar SVG
        // de forma síncrona durante a inicialização do XAML.
        InitializeComponent();
        DataContext = new PackagesPageViewModel(data);

        ViewModel.FocusListRequested += OnFocusListRequested;

        // "Nova versão" só faz sentido em páginas de atualização
        OrderByNewVersion_Menu.IsVisible = ViewModel.RoleIsUpdateLike;
        OrderByDownloadSize_Menu.IsVisible = ViewModel.DownloadSizeColumnVisible;
        OrderByReleaseDate_Menu.IsVisible = ViewModel.ReleaseDateColumnVisible;
        OrderByInstallerHost_Menu.IsVisible = ViewModel.InstallerHostColumnVisible;
        OrderByPrice_Menu.IsVisible = ViewModel.PriceColumnVisible;
        OrderByRelevance_Menu.IsVisible = ViewModel.RelevanceSortAvailable;
        PopulateColumnsSubmenu();
        if (OrderByButton.Flyout is MenuFlyout orderByFlyout)
            orderByFlyout.Opening += (_, _) => PopulateColumnsSubmenu();

        UpdateSortMenuChecks();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        UpdateSubtitleInlines();
        SyncFiltersButtonName();
        SyncOrderByButtonName();

        // Botão Recarregar vem antes dos itens específicos de cada página
        if (!ViewModel.DisableReload)
        {
            var reloadBtn = ViewModel.AddToolbarButton("avares://WinProvision.Gui/Assets/Symbols/arrow_clockwise_20_regular.svg", T("Reload"),
                ViewModel.TriggerReload);
            UpdateReloadButtonTooltip(reloadBtn);
        }

        GenerateToolBar(ViewModel);
        configureToolbar?.Invoke(ViewModel);
        InitializeToolbarOverflow();

        ViewModel.FilteredPackages.SelectionStateChanged += (_, _) => ScheduleSelectionGatesRefresh();
        PackageList.SelectionChanged += (_, _) => ScheduleSelectionGatesRefresh();
        ViewModel.FilteredPackagesRebuilding += SaveListSelection;
        ViewModel.FilteredPackagesRebuilt += RestoreListSelection;
        // Linhas já chegam marcadas (seleção preservada) sem disparar SelectionStateChanged.
        ViewModel.FilteredPackagesRebuilt += ScheduleSelectionGatesRefresh;
        ScheduleSelectionGatesRefresh();

        // Duplo clique em uma linha abre os detalhes; cabeçalhos e checkboxes são ignorados
        PackageList.DoubleTapped += (_, e) =>
        {
            if (e.Source is not Visual source) return;

            var ancestors = source.GetVisualAncestors().ToList();
            if (source is CheckBox || ancestors.Any(control => control is CheckBox)
                || (source is not DataGridRow && !ancestors.Any(control => control is DataGridRow)))
                return;

            _ = ShowDetailsForPackage(SelectedItem);
        };

        // CanUserSort é definido explicitamente: a ordenação por SortMemberPath depende de reflexão.
        foreach (var col in PackageList.Columns)
        {
            if (PackagesPageViewModel.SortIndexForColumn(col.Tag as string) is not null)
                col.CanUserSort = true;
        }
        PackageList.Sorting += (_, e) =>
        {
            e.Handled = true;
            if (PackagesPageViewModel.SortIndexForColumn(e.Column.Tag as string) is { } index)
                ViewModel.ToggleSort(index);
        };
        PackageList.AttachedToVisualTree += (_, _) => UpdateSortArrows();
        PackageList.PropertyChanged += (_, e) =>
        {
            if (e.Property == DataGrid.ItemsSourceProperty) UpdateSortArrows();
        };
        UpdateSortArrows();
        ApplyColumnSizing();
        AttachedToVisualTree += (_, _) =>
        {
            ViewModel.LoadColumnLayout();
            ApplyColumnSizing();
        };

        // Atalhos da lista: tratados na rota de túnel, porque o DataGrid engole Enter na rota de bolha
        PackageList.AddHandler(KeyDownEvent, PackageList_KeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);

        // Digitar um caractere com a lista focada redireciona para a busca global
        PackageList.TextInput += PackageList_TextInput;

        // Fecha o painel de filtros quando o splitter é arrastado abaixo do mínimo (modo inline)
        FilteringPanel.ColumnDefinitions[0]
            .GetObservable(ColumnDefinition.WidthProperty)
            .SubscribeTo(width =>
            {
                if (_isOverlayMode || !ViewModel.IsFilterPaneOpen) return;
                if (width.IsAbsolute && width.Value >= 100)
                {
                    _savedFilterPaneWidth = width.Value;
                    ViewModel.TrackedFilterPaneWidth = width.Value;
                }
                else if (width.IsAbsolute && width.Value < 100)
                {
                    _savedFilterPaneWidth = 220;
                    ViewModel.TrackedFilterPaneWidth = 220;
                    ViewModel.IsFilterPaneOpen = false;
                }
            });

        // Responsivo: alterna entre inline e sobreposição conforme a largura disponível
        FilteringPanel.GetObservable(BoundsProperty)
            .SubscribeTo(bounds => OnFilteringPanelWidthChanged(bounds.Width));

        // Cards em grade/ícones ocupam a linha inteira (como o UniformGridLayout do WinUI)
        GridViewItems.GetObservable(BoundsProperty)
            .SubscribeTo(bounds => UpdateGridCardWidth(bounds.Width));
        IconsViewItems.GetObservable(BoundsProperty)
            .SubscribeTo(bounds => UpdateIconCardWidth(bounds.Width));

        // Toque no fundo da sobreposição fecha o painel de filtros
        FilterOverlayBackdrop.PointerPressed += (_, _) => ViewModel.IsFilterPaneOpen = false;

        PackageList.AddHandler(ContextRequestedEvent, PackageList_ContextRequested, RoutingStrategies.Tunnel);

        _contextMenu = GenerateContextMenu();
        if (_contextMenu is not null)
        {
            PackageList.ContextMenu = _contextMenu;
            _contextMenu.Opening += (_, _) =>
            {
                if (SelectedItem is { } pkg) WhenShowingContextMenu(pkg);
            };
        }

        ViewModel.TrackedFilterPaneWidth = _savedFilterPaneWidth;
        UpdateFilterPaneColumn(ViewModel.IsFilterPaneOpen);
        InitializeDetailsPane();

        // Transições só são anexadas depois do estado inicial, para o lançamento não animar
        InlineSidePanel.Transitions = new Transitions
        {
            new TransformOperationsTransition
            {
                Property = Visual.RenderTransformProperty,
                Duration = FilterAnimationDuration,
                Easing = _fluentEntranceEasing,
            },
            new DoubleTransition
            {
                Property = Visual.OpacityProperty,
                Duration = FilterAnimationDuration,
                Easing = _fluentEntranceEasing,
            },
        };
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        switch (args.PropertyName)
        {
            case nameof(PackagesPageViewModel.SortFieldIndex):
            case nameof(PackagesPageViewModel.SortAscending):
                UpdateSortMenuChecks();
                SyncOrderByButtonName();
                UpdateSortArrows();
                break;
            case nameof(PackagesPageViewModel.DownloadSizeColumnVisible):
                OrderByDownloadSize_Menu.IsVisible = ViewModel.DownloadSizeColumnVisible;
                break;
            case nameof(PackagesPageViewModel.ReleaseDateColumnVisible):
                OrderByReleaseDate_Menu.IsVisible = ViewModel.ReleaseDateColumnVisible;
                break;
            case nameof(PackagesPageViewModel.InstallerHostColumnVisible):
                OrderByInstallerHost_Menu.IsVisible = ViewModel.InstallerHostColumnVisible;
                break;
            case nameof(PackagesPageViewModel.PriceColumnVisible):
                OrderByPrice_Menu.IsVisible = ViewModel.PriceColumnVisible;
                break;
            case nameof(PackagesPageViewModel.ColumnsFitToWindow):
                ApplyColumnSizing();
                break;
            case nameof(PackagesPageViewModel.IsFilterPaneOpen):
                SyncFiltersButtonName();
                UpdateFilterPaneColumn(ViewModel.IsFilterPaneOpen, animate: true);
                break;
            // Por último: UpdateSubtitle já atualizou segmentos e detalhe
            case nameof(PackagesPageViewModel.SubtitleAccessibleText):
                UpdateSubtitleInlines();
                break;
        }
    }

    // ─── Texto e tradução ─────────────────────────────────────────────────────

    /// <summary>Traduz a chave (pt-BR) e aplica os argumentos de formato, se houver.</summary>
    protected static string T(string key, params object[] args) =>
        args.Length == 0
            ? TranslateExtension.Translate(key)
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, TranslateExtension.Translate(key), args);

    /// <summary>Caminho avares de um ícone Fluent (MIT) já incluído em Platform.Icons.</summary>
    protected static string FluentIcon(string fileName) =>
        fileName.StartsWith("avares:", StringComparison.Ordinal) ? fileName : IconFolder + fileName;

    // ─── Abstratos: o WinProvision define a página concreta ───────────────────

    protected abstract void GenerateToolBar(PackagesPageViewModel vm);

    /// <summary>Executa a ação principal (instalar, desinstalar, atualizar) no pacote.</summary>
    protected abstract void PerformMainPackageAction(PackageRow? package);

    /// <summary>Abre os detalhes do pacote.</summary>
    protected abstract Task ShowDetailsForPackage(PackageRow? package);

    /// <summary>Abre as opções de instalação do pacote.</summary>
    protected abstract Task ShowInstallationOptionsForPackage(PackageRow? package);

    protected virtual ContextMenu? GenerateContextMenu() => null;

    protected virtual void WhenShowingContextMenu(PackageRow package) { }

    // ─── Ícones de menu ───────────────────────────────────────────────────────

    protected static SvgIcon LoadMenuIcon(string fileName) => new()
    {
        Path = FluentIcon(fileName),
        Width = 16,
        Height = 16,
    };

    /// <summary>Define o ícone e o texto do botão principal.</summary>
    protected void SetMainButton(string fileName, string label, Action onClick)
    {
        Toolbar.MainToolbarButtonIcon.Path = FluentIcon(fileName);
        Toolbar.MainToolbarButtonText.Text = label;
        AutomationProperties.SetName(Toolbar.MainToolbarButton, label);
        Toolbar.MainToolbarButton.Click += (_, _) => onClick();
    }

    protected void SetMainButtonDropdown(MenuFlyout flyout) => Toolbar.MainToolbarButtonDropdown.Flyout = flyout;

    protected void SetPageOptions(Control control) => PageOptions.Content = control;

    protected void SetMainButtonState(bool enabled, bool showDropdown = true)
    {
        Toolbar.MainToolbarButton.IsEnabled = enabled;
        Toolbar.MainToolbarButtonDropdown.IsVisible = showDropdown;
        // Sem a metade do dropdown, o botão principal arredonda também os cantos da direita
        Toolbar.MainToolbarButton.CornerRadius = showDropdown ? new CornerRadius(4, 0, 0, 4) : new CornerRadius(4);
        Toolbar.MainToolbarButton.Classes.Set("standalone", !showDropdown);
    }

    // ─── Barra de ferramentas e overflow ──────────────────────────────────────

    private void InitializeToolbarOverflow()
    {
        Toolbar.ToolBar.OverflowControl = Toolbar.ToolbarOverflowButton;

        Toolbar.ToolBar.Children.Remove(Toolbar.ToolbarOverflowButton);
        foreach (var entry in ViewModel.ToolbarEntries)
            Toolbar.ToolBar.Children.Add(entry.Control);
        Toolbar.ToolBar.Children.Add(Toolbar.ToolbarOverflowButton);

        _toolbarOverflowFlyout.Opening += (_, _) => PopulateToolbarOverflowFlyout();
        Toolbar.ToolbarOverflowButton.Flyout = _toolbarOverflowFlyout;
    }

    private void PopulateToolbarOverflowFlyout()
    {
        var items = new List<Control>();
        foreach (var control in Toolbar.ToolBar.OverflowedItems)
        {
            var entry = ViewModel.ToolbarEntries.FirstOrDefault(e => ReferenceEquals(e.Control, control));
            if (entry is null) continue;

            if (entry.Invoke is null && entry.InvokeAt is null)
            {
                if (items.Count > 0 && items[^1] is not Separator) items.Add(new Separator());
                continue;
            }

            var item = new MenuItem
            {
                Header = entry.Label,
                Icon = LoadMenuIcon(entry.IconName),
                IsEnabled = control.IsEnabled,
            };
            if (entry.InvokeAt is { } invokeAt)
                item.Click += (_, _) => Dispatcher.UIThread.Post(() => invokeAt(Toolbar.ToolbarOverflowButton));
            else if (entry.Invoke is { } invoke)
                item.Click += (_, _) => invoke();
            items.Add(item);
        }

        while (items.Count > 0 && items[^1] is Separator) items.RemoveAt(items.Count - 1);

        _toolbarOverflowFlyout.Items.Clear();
        foreach (var item in items) _toolbarOverflowFlyout.Items.Add(item);
    }

    private void UpdateReloadButtonTooltip(Button reloadButton)
    {
        ToolTip.SetTip(reloadButton, ViewModel.ReloadButtonTooltip);
        ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(PackagesPageViewModel.ReloadButtonTooltip))
                ToolTip.SetTip(reloadButton, ViewModel.ReloadButtonTooltip);
        };
    }

    private void OnFocusListRequested() => PackageList.Focus();

    public void FocusPackageList()
    {
        if (ViewModel.MegaQueryBoxEnabled)
            Dispatcher.UIThread.Post(() =>
            {
                if (!ViewModel.MegaQueryVisible) return;
                MegaQueryBlock.Focus();
            }, DispatcherPriority.ApplicationIdle);
        else
            ViewModel.RequestFocusList();
    }

    public void FilterPackages() => ViewModel.FilterPackages();

    // ─── Seleção do pacote ────────────────────────────────────────────────────

    /// <summary>Linha focada ou, se nada estiver focado, o único pacote marcado.</summary>
    protected PackageRow? SelectedItem
    {
        get
        {
            if (PackageList.SelectedItem is PackageWrapper w)
                return w.Package;

            var checkedPackages = ViewModel.FilteredPackages.GetCheckedPackages();
            return checkedPackages.Count == 1 ? checkedPackages[0].Package : null;
        }
    }

    protected bool HasSelectedItem => SelectedItem is not null;

    protected bool HasCheckedPackages => ViewModel.FilteredPackages.Any(w => w.IsChecked);

    private readonly List<(Control Control, Func<bool> CanExecute)> _selectionGates = [];
    private bool _selectionGatesRefreshPending;

    /// <summary>Mantém o controle habilitado enquanto <paramref name="canExecute"/> for verdadeiro.</summary>
    protected T EnableWhen<T>(T control, Func<bool> canExecute) where T : Control
    {
        _selectionGates.Add((control, canExecute));
        return control;
    }

    /// <summary>Habilita o botão principal e seu dropdown só com pelo menos um pacote marcado.</summary>
    protected void EnableMainButtonWhenPackagesChecked()
    {
        EnableWhen(Toolbar.MainToolbarButton, () => HasCheckedPackages);
        EnableWhen(Toolbar.MainToolbarButtonDropdown, () => HasCheckedPackages);
    }

    protected void RefreshSelectionGates()
    {
        foreach (var (control, canExecute) in _selectionGates)
            control.IsEnabled = canExecute();
    }

    // Marcar todos dispara uma notificação por linha; agrupa numa única atualização
    private void ScheduleSelectionGatesRefresh()
    {
        if (_selectionGatesRefreshPending) return;
        _selectionGatesRefreshPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _selectionGatesRefreshPending = false;
            RefreshSelectionGates();
        });
    }

    // ─── Menus de ordenação e colunas ─────────────────────────────────────────

    private static TextBlock? Check(bool show) =>
        show ? new TextBlock { Text = "✓", FontSize = 12 } : null;

    private void SyncFiltersButtonName()
    {
        string state = ViewModel.IsFilterPaneOpen ? T("Open") : T("Closed");
        AutomationProperties.SetName(Toolbar.ToggleFiltersButton, $"{T("Filters")}, {state}");
    }

    private void SyncOrderByButtonName()
    {
        string direction = ViewModel.SortAscending ? T("Ascending") : T("Descending");
        AutomationProperties.SetName(
            OrderByButton,
            T("{0}: {1}, {2}", T("Order by"), ViewModel.SortFieldName, direction));
    }

    // Os números são a informação que muda: semibold na cor do texto; as palavras mantêm o tom secundário
    private void UpdateSubtitleInlines()
    {
        var inlines = new InlineCollection();
        foreach (SubtitleSegment segment in ViewModel.SubtitleSegments)
        {
            var run = new Run(segment.Text);
            if (segment.IsNumber)
            {
                run.FontWeight = FontWeight.SemiBold;
                run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("TextFillColorPrimaryBrush"));
            }
            inlines.Add(run);
        }

        if (ViewModel.SubtitleDetail.Length > 0)
            inlines.Add(new Run(ViewModel.SubtitleDetail));

        MainSubtitle.Inlines = inlines;
        AutomationProperties.SetName(MainSubtitle, ViewModel.SubtitleAccessibleText);
    }

    private void UpdateSortMenuChecks()
    {
        OrderByRelevance_Menu.Icon = Check(ViewModel.SortFieldIndex == PackagesPageViewModel.RelevanceSortIndex);
        OrderByName_Menu.Icon = Check(ViewModel.SortFieldIndex == 0);
        OrderById_Menu.Icon = Check(ViewModel.SortFieldIndex == 1);
        OrderByVersion_Menu.Icon = Check(ViewModel.SortFieldIndex == 2);
        OrderByNewVersion_Menu.Icon = Check(ViewModel.SortFieldIndex == 3);
        OrderBySource_Menu.Icon = Check(ViewModel.SortFieldIndex == 4);
        OrderByDownloadSize_Menu.Icon = Check(ViewModel.SortFieldIndex == 5);
        OrderByReleaseDate_Menu.Icon = Check(ViewModel.SortFieldIndex == 6);
        OrderByInstallerHost_Menu.Icon = Check(ViewModel.SortFieldIndex == 7);
        OrderByPrice_Menu.Icon = Check(ViewModel.SortFieldIndex == 8);
        OrderByAscending_Menu.Icon = Check(ViewModel.SortAscending);
        OrderByDescending_Menu.Icon = Check(!ViewModel.SortAscending);
    }

    private void PopulateColumnsSubmenu()
    {
        Columns_Menu.Items.Clear();
        foreach (Control item in BuildColumnMenuItems()) Columns_Menu.Items.Add(item);
    }

    private List<Control> BuildColumnMenuItems()
    {
        var vm = ViewModel;
        var items = new List<Control>
        {
            ColumnMenuItem(vm, T("Package Name"), PackagesPageViewModel.NameColumn, vm.NameColumnVisible),
            ColumnMenuItem(vm, T("Package ID"), PackagesPageViewModel.IdColumn, vm.IdColumnVisible),
            ColumnMenuItem(vm, T("Version"), PackagesPageViewModel.VersionColumn, vm.VersionColumnVisible),
        };
        if (vm.RoleIsUpdateLike)
            items.Add(ColumnMenuItem(vm, T("New version"), PackagesPageViewModel.NewVersionColumn, vm.NewVersionHeaderVisible));
        items.Add(ColumnMenuItem(vm, T("Source"), PackagesPageViewModel.SourceColumn, vm.SourceColumnVisible));
        if (PackagesPageViewModel.OptionalColumnsAvailable)
        {
            items.Add(new Separator());
            items.Add(ColumnMenuItem(vm, T("Installer host"), PackagesPageViewModel.InstallerHostColumn, vm.InstallerHostColumnVisible));
            items.Add(ColumnMenuItem(vm, T("Download size"), PackagesPageViewModel.DownloadSizeColumn, vm.DownloadSizeColumnVisible));
            items.Add(ColumnMenuItem(vm, T("Release date"), PackagesPageViewModel.ReleaseDateColumn, vm.ReleaseDateColumnVisible));
        }
        if (vm.PriceColumnAvailable)
            items.Add(ColumnMenuItem(vm, T("Price"), PackagesPageViewModel.PriceColumn, vm.PriceColumnVisible));

        // Não deixa ocultar a última coluna visível
        var shown = items.OfType<MenuItem>().Where(item => item.IsChecked).ToList();
        if (shown.Count == 1) shown[0].IsEnabled = false;

        bool fit = vm.ColumnsFitToWindow;
        var fitItem = new MenuItem
        {
            Header = T("Fit columns to the window"),
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = fit,
        };
        fitItem.Click += (_, _) => vm.ColumnsFitToWindow = !fit;
        items.Add(new Separator());
        items.Add(fitItem);
        return items;
    }

    private void ApplyColumnSizing()
    {
        // A coluna do checkbox não tem Tag e mantém os 40 px, como no UniGetUI.
        foreach (var column in PackageList.Columns.Where(column => column.Tag is string))
            column.Width = ViewModel.ColumnsFitToWindow
                ? new DataGridLength(1, DataGridLengthUnitType.Star)
                : DataGridLength.Auto;
    }

    private static MenuItem ColumnMenuItem(PackagesPageViewModel vm, string label, string column, bool isChecked)
    {
        var item = new MenuItem
        {
            Header = label,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = isChecked,
        };
        item.Click += (_, _) => vm.SetColumnVisible(column, !isChecked);
        return item;
    }

    private void PackageList_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Visual source
            || (source is not DataGridColumnHeader && source.FindAncestorOfType<DataGridColumnHeader>() is null))
            return;

        e.Handled = true;
        var menu = new ContextMenu();
        foreach (Control item in BuildColumnMenuItems()) menu.Items.Add(item);
        menu.Open(PackageList);
    }

    // ─── Ordenação e seleção da lista ─────────────────────────────────────────

    private object? _selectedItemBeforeRebuild;
    private List<object>? _selectedItemsBeforeRebuild;

    private void SaveListSelection()
    {
        _selectedItemBeforeRebuild = PackageList.SelectedItem;
        _selectedItemsBeforeRebuild = PackageList.SelectedItems.Cast<object>().ToList();
    }

    private void RestoreListSelection()
    {
        object? primary = _selectedItemBeforeRebuild;
        List<object>? items = _selectedItemsBeforeRebuild;
        _selectedItemBeforeRebuild = null;
        _selectedItemsBeforeRebuild = null;
        if (primary is null || items is null) return;

        var present = new HashSet<object>(ViewModel.FilteredPackages, ReferenceEqualityComparer.Instance);
        if (present.Contains(primary)) PackageList.SelectedItem = primary;
        foreach (object item in items)
        {
            if (!ReferenceEquals(item, primary) && present.Contains(item))
                PackageList.SelectedItems.Add(item);
        }
    }

    private void UpdateSortArrows()
    {
        var view = PackageList.CollectionView;
        if (view is null) return;
        bool ascending = ViewModel.SortAscending;
        var direction = ascending ? ListSortDirection.Ascending : ListSortDirection.Descending;
        int sortIndex = ViewModel.SortFieldIndex;
        using (view.DeferRefresh())
        {
            view.SortDescriptions.Clear();
            foreach (var col in PackageList.Columns)
            {
                if (PackagesPageViewModel.SortIndexForColumn(col.Tag as string) != sortIndex)
                {
                    col.CustomSortComparer = null;
                    continue;
                }

                var comparer = ObservablePackageCollection.GetColumnComparer(
                    PackagesPageViewModel.SorterForIndex(sortIndex), ascending);
                col.CustomSortComparer = comparer;
                view.SortDescriptions.Add(DataGridSortDescription.FromComparer(comparer, direction));
            }
        }
    }

    // ─── Atalhos de teclado ───────────────────────────────────────────────────

    // Rótulos dos atalhos nos menus; a tecla é tratada em PackageList_KeyDown
    protected const string MainActionShortcut = "Ctrl+Enter";
    protected const string OptionsShortcut = "Alt+Enter";
    protected const string DetailsShortcut = "Enter";

    /// <summary>Cabeçalho de menu com o rótulo à esquerda e o atalho apagado à direita.</summary>
    protected static Control ShortcutHeader(string label, string shortcut)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var hint = new TextBlock
        {
            Text = shortcut,
            Opacity = 0.6,
            Margin = new Thickness(24, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(hint, 1);
        grid.Children.Add(hint);
        return grid;
    }

    private void PackageList_KeyDown(object? sender, KeyEventArgs e)
    {
        var pkg = SelectedItem;
        if (pkg is null) return;

        bool ctrl = e.KeyModifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);

        if (e.Key is Key.Enter or Key.Return)
        {
            if (alt)
                _ = ShowInstallationOptionsForPackage(pkg);
            else if (ctrl)
                PerformMainPackageAction(pkg);
            else
                _ = ShowDetailsForPackage(pkg);
            e.Handled = true;
        }
    }

    private void PackageList_TextInput(object? sender, TextInputEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text)) return;

        // Acrescenta o caractere à consulta atual e move o foco para a busca
        ViewModel.GlobalQueryText += e.Text;
        RequestSearchFocus();
        e.Handled = true;
    }

    /// <summary>Pede à janela principal para focar a caixa de busca global. Chamado pela página concreta.</summary>
    public event Action? SearchFocusRequested;

    private void RequestSearchFocus() => SearchFocusRequested?.Invoke();

    // ─── IKeyboardShortcutListener / IEnterLeaveListener / ISearchBoxPage ─────

    public void SearchTriggered() => RequestSearchFocus();

    public void ReloadTriggered() => ViewModel.TriggerReload();

    public void SelectAllTriggered() => ViewModel.ToggleSelectAll();

    public void DetailsTriggered()
    {
        if (SelectedItem is { } pkg) _ = ShowDetailsForPackage(pkg);
    }

    public virtual void OnEnter() => ViewModel.ReloadIfManagerBecameReady();

    public virtual void OnLeave() { }

    public string QueryBackup
    {
        get => ViewModel.QueryBackup;
        set => ViewModel.QueryBackup = value;
    }

    public string SearchBoxPlaceholder => ViewModel.SearchBoxPlaceholder;

    private void MegaQueryBlock_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter || e.Key == Key.Return)
            ViewModel.SubmitSearch();
    }

    // ─── Painel de filtros: largura e animações ───────────────────────────────

    private void OnFilteringPanelWidthChanged(double width)
    {
        if (width <= 0) return; // layout ainda não concluído
        bool shouldBeOverlay = width < 1000;
        if (shouldBeOverlay == _isOverlayMode)
        {
            UpdateDetailsPaneLayout();
            return;
        }

        _isOverlayMode = shouldBeOverlay;
        ViewModel.FilterPaneOverlaysContent = _isOverlayMode;

        // Trocar de modo não altera a escolha lógica (aberto/fechado); só ativa a versão visual certa
        UpdateFilterPaneColumn(ViewModel.IsFilterPaneOpen);
        UpdateDetailsPaneLayout();
    }

    private void UpdateFilterPaneColumn(bool open, bool animate = false)
    {
        if (FilteringPanel.ColumnDefinitions.Count < 2) return;

        if (_isOverlayMode)
        {
            DeactivateInlineFilterPane();

            FilteringPanel.ColumnDefinitions[0].Width = new GridLength(0);
            FilteringPanel.ColumnDefinitions[1].Width = new GridLength(0);
            OverlaySidePanel.Width = _savedFilterPaneWidth;

            if (animate)
                AnimateOverlayFilterPane(open);
            else
                SetOverlayFilterPaneInstant(open);
        }
        else
        {
            DeactivateOverlayFilterPane();
            RestoreInlineSidePanelLayout();

            if (animate)
            {
                AnimateInlineFilterPane(open);
            }
            else
            {
                InlineSidePanel.IsVisible = open;
                SetInlineSidePanelTransformInstant(open ? 0 : -_savedFilterPaneWidth);
                FilteringPanel.ColumnDefinitions[0].Width = open ? new GridLength(_savedFilterPaneWidth) : new GridLength(0);
                FilteringPanel.ColumnDefinitions[1].Width = open ? new GridLength(12) : new GridLength(0);
            }
        }
    }

    private async void AnimateOverlayFilterPane(bool open)
    {
        _overlayFilterPaneAnimCts?.Cancel();
        var cts = new CancellationTokenSource();
        _overlayFilterPaneAnimCts = cts;

        var paneVisual = ElementComposition.GetElementVisual(OverlaySidePanel);
        var backdropVisual = ElementComposition.GetElementVisual(FilterOverlayBackdrop);
        if (paneVisual is null || backdropVisual is null)
        {
            SetOverlayFilterPaneInstant(open);
            return;
        }

        paneVisual.StopAnimation("Offset");
        paneVisual.StopAnimation("Opacity");
        backdropVisual.StopAnimation("Opacity");
        double restingOffsetX = _overlayRestingOffsetX ??= paneVisual.Offset.X;
        paneVisual.Offset = new Vector3D(
            (float)restingOffsetX, paneVisual.Offset.Y, paneVisual.Offset.Z);

        if (open)
        {
            OverlaySidePanel.IsVisible = true;
            FilterOverlayBackdrop.IsVisible = true;
            StartCompositionOffsetAnimation(paneVisual, restingOffsetX, -_savedFilterPaneWidth, 0);
            StartCompositionOpacityAnimation(paneVisual, 0, 1);
            StartCompositionOpacityAnimation(backdropVisual, 0, 1);
            return;
        }

        StartCompositionOffsetAnimation(paneVisual, restingOffsetX, 0, -_savedFilterPaneWidth);
        StartCompositionOpacityAnimation(paneVisual, 1, 0);
        StartCompositionOpacityAnimation(backdropVisual, 1, 0);
        try { await Task.Delay(FilterAnimationDuration, cts.Token); }
        catch (TaskCanceledException) { return; }
        if (!ReferenceEquals(_overlayFilterPaneAnimCts, cts) || cts.IsCancellationRequested) return;

        paneVisual.StopAnimation("Offset");
        paneVisual.StopAnimation("Opacity");
        backdropVisual.StopAnimation("Opacity");
        paneVisual.Offset = new Vector3D((float)restingOffsetX, paneVisual.Offset.Y, paneVisual.Offset.Z);
        paneVisual.Opacity = 1;
        backdropVisual.Opacity = 1;
        OverlaySidePanel.IsVisible = false;
        FilterOverlayBackdrop.IsVisible = false;
    }

    private void StartCompositionOffsetAnimation(CompositionVisual visual, double restingOffsetX, double fromX, double toX)
    {
        var animation = visual.Compositor.CreateVector3DKeyFrameAnimation();
        animation.Duration = FilterAnimationDuration;
        for (int step = 0; step <= 20; step++)
        {
            float progress = step / 20f;
            double eased = _fluentEntranceEasing.Ease(progress);
            double x = fromX + ((toX - fromX) * eased);
            animation.InsertKeyFrame(progress,
                new Vector3D((float)(restingOffsetX + x), visual.Offset.Y, visual.Offset.Z));
        }
        visual.StartAnimation("Offset", animation);
    }

    private void StartCompositionOpacityAnimation(CompositionVisual visual, double from, double to)
    {
        var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
        animation.Duration = FilterAnimationDuration;
        for (int step = 0; step <= 20; step++)
        {
            float progress = step / 20f;
            double eased = _fluentEntranceEasing.Ease(progress);
            animation.InsertKeyFrame(progress, (float)(from + ((to - from) * eased)));
        }
        visual.StartAnimation("Opacity", animation);
    }

    private void SetOverlayFilterPaneInstant(bool open)
    {
        _overlayFilterPaneAnimCts?.Cancel();
        OverlaySidePanel.IsVisible = open;
        FilterOverlayBackdrop.IsVisible = open;

        if (ElementComposition.GetElementVisual(OverlaySidePanel) is not { } paneVisual ||
            ElementComposition.GetElementVisual(FilterOverlayBackdrop) is not { } backdropVisual)
            return;

        paneVisual.StopAnimation("Offset");
        paneVisual.StopAnimation("Opacity");
        backdropVisual.StopAnimation("Opacity");
        double restingOffsetX = _overlayRestingOffsetX ??= paneVisual.Offset.X;
        paneVisual.Offset = new Vector3D(
            (float)(restingOffsetX + (open ? 0 : -_savedFilterPaneWidth)),
            paneVisual.Offset.Y,
            paneVisual.Offset.Z);
        paneVisual.Opacity = open ? 1 : 0;
        backdropVisual.Opacity = open ? 1 : 0;
    }

    private void DeactivateOverlayFilterPane()
    {
        SetOverlayFilterPaneInstant(false);
        OverlaySidePanel.IsVisible = false;
        FilterOverlayBackdrop.IsVisible = false;
    }

    private void DeactivateInlineFilterPane()
    {
        _inlineFilterPaneAnimCts?.Cancel();
        RestoreInlineSidePanelLayout();
        SetInlineSidePanelTransformInstant(0);
        InlineSidePanel.IsVisible = false;
    }

    // A coluna é reservada/liberada de uma vez (um único reflow) e o painel desliza via RenderTransform:
    // animar a largura da coluna a cada quadro reflowava a lista e travava.
    private async void AnimateInlineFilterPane(bool open)
    {
        _inlineFilterPaneAnimCts?.Cancel();
        var cts = new CancellationTokenSource();
        _inlineFilterPaneAnimCts = cts;

        var col0 = FilteringPanel.ColumnDefinitions[0];
        var col1 = FilteringPanel.ColumnDefinitions[1];

        if (open)
        {
            col0.Width = new GridLength(_savedFilterPaneWidth);
            col1.Width = new GridLength(12);
            InlineSidePanel.IsVisible = true;
            InlineSidePanel.RenderTransform = TranslateX(0);
        }
        else
        {
            // Libera a largura da lista já e deixa o painel flutuando sobre ela enquanto desliza para fora
            double w = _savedFilterPaneWidth;
            Grid.SetColumnSpan(InlineSidePanel, 3);
            InlineSidePanel.ZIndex = 10;
            InlineSidePanel.Width = w;
            InlineSidePanel.HorizontalAlignment = HorizontalAlignment.Left;
            InlineSidePanel.CornerRadius = new CornerRadius(0, 8, 8, 0);
            InlineSidePanel.BorderThickness = new Thickness(0, 1, 1, 1);
            _inlineSidePanelBgBinding ??= InlineSidePanel.Bind(
                Border.BackgroundProperty,
                this.GetResourceObservable("AppWindowBackground"));
            col0.Width = new GridLength(0);
            col1.Width = new GridLength(0);

            InlineSidePanel.RenderTransform = TranslateX(-w);
            try { await Task.Delay(FilterAnimationDuration, cts.Token); }
            catch (TaskCanceledException) { return; }
            if (!ReferenceEquals(_inlineFilterPaneAnimCts, cts) || cts.IsCancellationRequested) return;
            InlineSidePanel.IsVisible = false;
            RestoreInlineSidePanelLayout();
        }
    }

    private static TransformOperations TranslateX(double x)
        => TransformOperations.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"translateX({x}px)"));

    private void SetInlineSidePanelTransformInstant(double translateX)
    {
        var transitions = InlineSidePanel.Transitions;
        InlineSidePanel.Transitions = null;
        InlineSidePanel.RenderTransform = TranslateX(translateX);
        InlineSidePanel.Transitions = transitions;
    }

    private void RestoreInlineSidePanelLayout()
    {
        Grid.SetColumnSpan(InlineSidePanel, 1);
        InlineSidePanel.ZIndex = 0;
        InlineSidePanel.Width = double.NaN;
        InlineSidePanel.HorizontalAlignment = HorizontalAlignment.Stretch;
        InlineSidePanel.CornerRadius = new CornerRadius(8);
        InlineSidePanel.BorderThickness = new Thickness(0);
        _inlineSidePanelBgBinding?.Dispose();
        _inlineSidePanelBgBinding = null;
        InlineSidePanel.Background = null;
    }

    // ─── Grade e ícones: largura dos cartões ──────────────────────────────────

    // Encaixa o máximo de colunas de pelo menos 275px e divide a linha igualmente
    private void UpdateGridCardWidth(double availableWidth)
    {
        if (availableWidth <= 0) return;
        const double minSlotWidth = 275 + 8; // cartão 275px + margem 4px de cada lado
        int columns = Math.Max(1, (int)(availableWidth / minSlotWidth));
        ViewModel.GridCardWidth = Math.Floor(availableWidth / columns);
    }

    private void UpdateIconCardWidth(double availableWidth)
    {
        if (availableWidth <= 0) return;
        const double minSlotWidth = 128 + 8; // bloco 128px + margem 4px de cada lado
        int columns = Math.Max(1, (int)(availableWidth / minSlotWidth));
        ViewModel.IconCardWidth = Math.Floor(availableWidth / columns);
    }

    private void CardOverflowButton_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PackageWrapper wrapper } button) return;
        PackageList.SelectedItem = wrapper;
        if (_contextMenu is null) return;
        WhenShowingContextMenu(wrapper.Package);
        _contextMenu.PlacementTarget = button;
        _contextMenu.Open();
        e.Handled = true;
    }
}
