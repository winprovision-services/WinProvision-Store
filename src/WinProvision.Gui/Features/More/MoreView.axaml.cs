// Porte de UniGetUI.Avalonia.Views.Pages.MorePage — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-67).
// Como no original: blocos das páginas enviadas a "Mais" (reordenáveis e arrastáveis de volta à barra),
// ferramentas e rodapé com versão, atualizações e sair. Notas de versão e ajuda abrem no GitHub.
using System.Collections.Specialized;
using System.Diagnostics;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.Search;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using WinProvision.Core.Diagnostics;
using WinProvision.Platform.Localization;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shell;
using WinProvision.Gui.Shell.Navigation;

namespace WinProvision.Gui.Features.More;

public partial class MoreView : UserControl, INavigationDropTarget
{
    private ViewSearch.Panels? _search;

    public ISearchBoxPage Search => _search ??= new ViewSearch.Panels(Localizer.T("Search pages and tools"),
        () => [PageTiles, ToolTiles]);

    private const double DragThreshold = 6d;
    private const double TileSpacing = 8;
    private const string Repository = "https://github.com/winprovision-services/WinProvision-Store";
    private const string Icons = "avares://WinProvision.Gui/Assets/Icons/fluent/mcp/";

    private readonly Dictionary<NavItem, Button> _tiles = [];
    private readonly Dictionary<NavItem, (Border Badge, TextBlock Text)> _badges = [];
    private MainWindowViewModel? _viewModel;

    private Button? _dragCandidate;
    private Point _dragStart;
    private bool _isDragging;
    private DragGhost? _dragGhost;
    private Point _dragGrabOffset;
    private Point _lastDragPoint;
    private readonly EdgeAutoScroller _autoScroller;
    private NavItem[] _orderBeforeDrag = [];
    private INavigationDropTarget? _dropTarget;
    private int? _dropTargetIndex;
    private TopLevel? _dragTopLevel;
    private IPointer? _dragPointer;

    public MoreView()
    {
        InitializeComponent();
        VersionText.Text = $"WinProvision Store versão {typeof(MoreView).Assembly.GetName().Version?.ToString(3)}";
        _autoScroller = new EdgeAutoScroller(RefreshDropTarget);
        PageTiles.AddHandler(PointerPressedEvent, PageTiles_PointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        PageTiles.AddHandler(PointerMovedEvent, PageTiles_PointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        PageTiles.AddHandler(PointerReleasedEvent, PageTiles_PointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        PageTiles.PointerCaptureLost += (_, _) => EndDrag(commit: false);
        PageTiles.SizeChanged += (_, e) => FitTilesToRow(PageTiles, e.NewSize.Width);
        ToolTiles.SizeChanged += (_, e) => FitTilesToRow(ToolTiles, e.NewSize.Width);
    }

    private static void FitTilesToRow(WrapPanel panel, double availableWidth)
    {
        if (availableWidth <= 0)
            return;
        var columns = Math.Max(1, (int)(availableWidth / (TileSize.Width + TileSpacing)));
        panel.ItemWidth = Math.Floor(availableWidth / columns);
    }

    private NavItem[] PageTileOrder => [.. PageTiles.Children.OfType<Button>().Select(tile => (NavItem)tile.Tag!)];

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
            _viewModel.MoreNavItems.CollectionChanged -= MorePages_Changed;
        _viewModel = DataContext as MainWindowViewModel;
        ToolTiles.Children.Clear();
        if (_viewModel is null)
            return;

        _viewModel.MoreNavItems.CollectionChanged += MorePages_Changed;
        foreach (var tool in _viewModel.ToolItems)
            ToolTiles.Children.Add(CreateTile(tool));
        ToolTiles.Children.Add(CreateTile(Tool("ReleaseNotes", Localizer.T("Release notes (more)"), "document_20_regular.svg"),
            () => Open(Repository + "/releases")));
        ToolTiles.Children.Add(CreateTile(Tool("Help", Localizer.T("Help"), "globe_20_regular.svg"), () => Open(Repository + "#readme")));
        ToolTiles.Children.Add(CreateTile(Tool("About", Localizer.T("About"), "info_20_regular.svg"), ShowAbout));
        RebuildPageTiles();

        static NavItem Tool(string key, string title, string icon) => new(key, title, Icons + icon, "BLOCO-67");
    }

    // A coleção muda item a item; os blocos são refeitos de uma vez.
    private void MorePages_Changed(object? sender, NotifyCollectionChangedEventArgs e) => RebuildPageTiles();

    private void RebuildPageTiles()
    {
        EndDrag(commit: false);
        PageTiles.Children.Clear();
        foreach (var page in _viewModel?.MoreNavItems.ToArray() ?? [])
            PageTiles.Children.Add(TileFor(page));
        UpdateEmptyState();
        _search?.Refresh();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Extensões podem ter sido ativadas enquanto a página estava escondida.
        if (change.Property == IsVisibleProperty && IsVisible && _viewModel is not null)
            UpdateEmptyState();
    }

    private void UpdateEmptyState()
    {
        var empty = PageTiles.Children.Count == 0;
        PagesHeader.IsVisible = !empty;
        EmptyPagesCard.IsVisible = empty;
        if (!empty || _viewModel is null)
            return;

        var extensionsOff = _viewModel.HasDisabledExtensions;
        BrowseExtensionsButton.IsVisible = extensionsOff;
        EmptyPagesTitle.Text = extensionsOff ? "Adicionar mais páginas" : "Mantenha o menu de navegação curto";
        EmptyPagesText.Text = extensionsOff
            ? "Ative extensões para as páginas delas aparecerem aqui. Você também pode arrastar uma página do menu de navegação até Mais, ou clicar nele com o botão direito, para mantê-la aqui."
            : "Arraste uma página do menu de navegação até Mais, ou clique nele com o botão direito, para mantê-la aqui.";
    }

    private Button TileFor(NavItem page)
    {
        if (!_tiles.TryGetValue(page, out var tile))
        {
            tile = _tiles[page] = CreateTile(page);
            var pin = new MenuItem { Header = "Fixar no menu de navegação" };
            pin.Click += (_, _) => _viewModel?.PinPageToSidebar(page);
            tile.ContextMenu = new ContextMenu { Items = { pin } };
        }

        tile.Classes.Set("dragging", false);
        return tile;
    }

    private Button CreateTile(NavItem page, Action? open = null)
    {
        var badgeText = new TextBlock { FontSize = 10, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        badgeText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("TextOnAccentFillColorPrimaryBrush"));
        var badge = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(5, 1),
            MinWidth = 18,
            Height = 18,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Child = badgeText,
        };
        badge.Bind(Border.BackgroundProperty, this.GetResourceObservable("AccentFillColorDefaultBrush"));
        _badges[page] = (badge, badgeText);
        SyncBadge(page);
        page.PropertyChanged += (_, _) => SyncBadge(page);

        var panel = new Panel();
        panel.Children.Add(BuildTileContent(page));
        panel.Children.Add(badge);
        var tile = new Button { Tag = page, Content = panel };
        tile.Classes.Add("more-tile");
        AutomationProperties.SetName(tile, page.Title);
        ToolTip.SetTip(tile, page.Title);
        tile.Click += (_, _) =>
        {
            if (open is not null)
                open();
            else
                _viewModel?.SelectNav(page);
        };
        return tile;
    }

    private void SyncBadge(NavItem page)
    {
        var (badge, text) = _badges[page];
        badge.IsVisible = page.HasBadge;
        text.Text = page.BadgeText;
    }

    private static void Open(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            AppLog.Error(ex, "abrir-link");
        }
    }

    private async void ShowAbout() => await AboutDialog.ShowAsync(this);

    private void BrowseExtensions_Click(object? sender, RoutedEventArgs e) => _viewModel?.RequestExtensions();

    private void CheckForUpdates_Click(object? sender, RoutedEventArgs e) => Open(Repository + "/releases/latest");

    // Fechar a janela passa pela pergunta sobre coleção não salva.
    private void Quit_Click(object? sender, RoutedEventArgs e) => (TopLevel.GetTopLevel(this) as Window)?.Close();

    private static Grid BuildTileContent(NavItem page)
    {
        Control icon = page.ProviderIconId is { } providerIconId
            ? new ProviderIcon { ProviderId = providerIconId, Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left }
            : new SvgIcon
            {
                Path = page.IconPath,
                Width = 28,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        var label = new TextBlock
        {
            Text = page.Title,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        Grid.SetRow(label, 1);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(icon);
        grid.Children.Add(label);
        return grid;
    }

    internal static Border CreateDragGhost(NavItem page, Control resourceHost, Size size)
    {
        var ghost = new Border
        {
            Width = size.Width,
            Height = size.Height,
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Opacity = 0.9,
            IsHitTestVisible = false,
            Child = BuildTileContent(page),
        };
        ghost.Bind(Border.BackgroundProperty, resourceHost.GetResourceObservable("SettingsCardBackground"));
        ghost.Bind(Border.BorderBrushProperty, resourceHost.GetResourceObservable("AccentFillColorDefaultBrush"));
        return ghost;
    }

    private void PageTiles_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragCandidate = null;
        if (!e.GetCurrentPoint(PageTiles).Properties.IsLeftButtonPressed
            || (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not { } tile
            || !PageTiles.Children.Contains(tile))
            return;

        _dragCandidate = tile;
        _dragStart = e.GetPosition(PageTiles);
        _dragGrabOffset = e.GetPosition(tile);
    }

    private void PageTiles_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragCandidate is not { } tile)
            return;

        if (!_isDragging)
        {
            if (!e.GetCurrentPoint(PageTiles).Properties.IsLeftButtonPressed)
            {
                _dragCandidate = null;
                return;
            }
            Vector moved = e.GetPosition(PageTiles) - _dragStart;
            if (Math.Abs(moved.X) < DragThreshold && Math.Abs(moved.Y) < DragThreshold)
                return;
            if (!BeginDrag(tile))
                return;
            _dragPointer = e.Pointer;
            e.Pointer.Capture(PageTiles);
        }

        UpdateDrag(e);
        e.Handled = true;
    }

    private void PageTiles_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isDragging)
        {
            _dragCandidate = null;
            return;
        }

        UpdateDrag(e);
        EndDrag(commit: true);
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private bool BeginDrag(Button tile)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel
            || DragGhost.Show(this, CreateDragGhost((NavItem)tile.Tag!, this, tile.Bounds.Size), _dragGrabOffset) is not { } ghost)
        {
            _dragCandidate = null;
            return false;
        }

        _isDragging = true;
        _orderBeforeDrag = PageTileOrder;
        _dragGhost = ghost;
        tile.Classes.Set("dragging", true);
        _dragTopLevel = topLevel;
        _dragTopLevel.AddHandler(KeyDownEvent, DragTopLevel_KeyDown, RoutingStrategies.Tunnel);
        return true;
    }

    internal static readonly Size TileSize = new(168, 104);
    public int? UpdateExternalDrop(Point pointInTopLevel)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel
            || !IsEffectivelyVisible
            || topLevel.TranslatePoint(pointInTopLevel, this) is not { } inPage
            || !new Rect(Bounds.Size).Contains(inPage)
            || topLevel.TranslatePoint(pointInTopLevel, PageTiles) is not { } inPanel)
        {
            EndExternalDrop();
            return null;
        }

        Control[] tiles = [.. PageTiles.Children];
        int index = tiles.Count(tile => inPanel.Y > tile.Bounds.Bottom
            || (inPanel.Y >= tile.Bounds.Top && inPanel.X > tile.Bounds.Center.X));

        Rect anchor = tiles.Length == 0 ? new Rect(new Point(0, 0), TileSize)
            : index < tiles.Length ? tiles[index].Bounds
            : AfterLastTile(tiles[^1]);
        Canvas.SetLeft(PageDropIndicator, anchor.X - 5.5);
        Canvas.SetTop(PageDropIndicator, anchor.Y);
        PageDropIndicator.Height = anchor.Height;
        PageDropIndicator.IsVisible = true;
        PageDropZone.Classes.Set("drop-active", true);
        PageTiles.MinHeight = TileSize.Height;
        return index;
    }

    private Rect AfterLastTile(Control last)
    {
        double nextLeft = last.Bounds.Right + last.Margin.Right;
        return nextLeft + last.Bounds.Width <= PageTiles.Bounds.Width
            ? new Rect(new Point(nextLeft, last.Bounds.Top), last.Bounds.Size)
            : new Rect(new Point(0, last.Bounds.Bottom + last.Margin.Bottom), last.Bounds.Size);
    }

    public ScrollViewer? DropScrollViewer => PageScroller;

    public void EndExternalDrop()
    {
        PageDropIndicator.IsVisible = false;
        PageDropZone.Classes.Set("drop-active", false);
        PageTiles.MinHeight = 0;
    }

    private void UpdateDrag(PointerEventArgs e)
    {
        if (_dragCandidate is not { } tile || _dragGhost is null || _dragTopLevel is null)
            return;

        _dragGhost.Move(e);
        _lastDragPoint = e.GetPosition(_dragTopLevel);
        RefreshDropTarget();
        _autoScroller.Update(_dropTarget?.DropScrollViewer ?? PageScroller, _dragTopLevel, _lastDragPoint);
        if (_dropTargetIndex is not null)
            return;

        Point inPanel = e.GetPosition(PageTiles);
        int from = PageTiles.Children.IndexOf(tile);
        for (int i = 0; i < PageTiles.Children.Count; i++)
        {
            if (i != from && PageTiles.Children[i].Bounds.Contains(inPanel))
            {
                PageTiles.Children.Move(from, i);
                break;
            }
        }
    }

    private void RefreshDropTarget()
    {
        if (!_isDragging || _dragTopLevel is null)
            return;

        INavigationDropTarget? target = NavigationDropTargets.At(_dragTopLevel, _lastDragPoint, this);
        if (!ReferenceEquals(target, _dropTarget))
            _dropTarget?.EndExternalDrop();
        _dropTarget = target;
        _dropTargetIndex = target?.UpdateExternalDrop(_lastDragPoint);
    }

    private void DragTopLevel_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Escape)
            return;

        IPointer? pointer = _dragPointer;
        EndDrag(commit: false);
        pointer?.Capture(null);
        e.Handled = true;
    }

    private void EndDrag(bool commit)
    {
        if (!_isDragging)
        {
            _dragCandidate = null;
            return;
        }

        Button? tile = _dragCandidate;
        INavigationDropTarget? target = _dropTarget;
        int? targetIndex = _dropTargetIndex;
        NavItem[] before = _orderBeforeDrag;

        _isDragging = false;
        _dragCandidate = null;
        _dropTarget = null;
        _dropTargetIndex = null;
        _dragPointer = null;
        _dragTopLevel?.RemoveHandler(KeyDownEvent, DragTopLevel_KeyDown);
        _dragTopLevel = null;
        target?.EndExternalDrop();
        _autoScroller.Stop();
        _dragGhost?.Remove();
        _dragGhost = null;
        tile?.Classes.Set("dragging", false);

        if (tile?.Tag is not NavItem page)
            return;

        if (commit && target is SidebarView && targetIndex is { } index)
        {
            _viewModel?.PinPageToSidebar(page, index);
            return;
        }

        NavItem[] after = PageTileOrder;
        if (commit && !after.SequenceEqual(before))
        {
            _viewModel?.ReorderMorePages(after);
            return;
        }

        if (!after.SequenceEqual(before))
            RebuildPageTiles();
    }
}
