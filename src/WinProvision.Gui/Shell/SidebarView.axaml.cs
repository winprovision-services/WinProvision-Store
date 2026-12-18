// Porte adaptado de UniGetUI.Avalonia.Views.SidebarView — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31, BLOCO-67).
// As duas listas (principal e rodapé) compartilham a seleção por código, sem TwoWay. As páginas da lista
// principal podem ser reordenadas ou enviadas a "Mais" arrastando, pelo teclado (Alt+setas) ou pelo botão direito.
using WinProvision.Platform.Localization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using WinProvision.Gui.Features.More;
using WinProvision.Gui.Shell.Navigation;

namespace WinProvision.Gui.Shell;

public partial class SidebarView : UserControl, INavigationDropTarget
{
    private const double DragThreshold = 6d;

    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<SidebarView, bool>(nameof(ShowLabels));

    private ListBoxItem? _dragCandidate;
    private NavItem? _pendingNavigation;
    private Point _dragStart;
    private bool _isDragging;
    private ListBoxItem[] _dragItems = [];
    private double[] _dragTops = [];
    private int _dragFromIndex;
    private int _dragTargetIndex;
    private bool _dragOverMore;
    private INavigationDropTarget? _dropTarget;
    private int? _dropTargetIndex;
    private DragGhost? _dragGhost;
    private Point _lastDragPoint;
    private EdgeAutoScroller? _autoScroller;
    private TopLevel? _dragTopLevel;
    private IPointer? _dragPointer;

    /// <summary>Falso: trilho só com ícones. Verdadeiro: painel com rótulos.</summary>
    public bool ShowLabels
    {
        get => GetValue(ShowLabelsProperty);
        set => SetValue(ShowLabelsProperty, value);
    }

    public SidebarView()
    {
        InitializeComponent();
        NavListBox.ContainerPrepared += MarkNavItem;
        FooterListBox.ContainerPrepared += MarkNavItem;
        LayoutUpdated += (_, _) => UpdateSelectionPill();
        SidebarLayout.ContextRequested += ShowPinMenu;

        NavListBox.AddHandler(PointerPressedEvent, NavListBox_PointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        NavListBox.AddHandler(PointerMovedEvent, NavListBox_PointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        NavListBox.AddHandler(PointerReleasedEvent, NavListBox_PointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        NavListBox.AddHandler(KeyDownEvent, NavListBox_KeyDown, RoutingStrategies.Tunnel);
        NavListBox.PointerCaptureLost += (_, _) => EndDrag(commit: false);
        // "Mais" já fica marcado nas páginas alcançadas por ele: o clique volta à página mesmo sem mudar a seleção.
        FooterListBox.Tapped += (_, e) =>
        {
            if (ViewModel is { } viewModel && ItemAt(e.Source)?.DataContext == viewModel.MoreItem)
                viewModel.SelectNav(viewModel.MoreItem);
        };
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private Visual DragSurface => NavListBox.ItemsPanelRoot ?? (Visual)NavListBox;

    private Control? MoreContainer => ViewModel is { } viewModel ? FooterListBox.ContainerFromItem(viewModel.MoreItem) : null;

    private static ListBoxItem? ItemAt(object? source) => (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);

    private static void MarkNavItem(object? sender, ContainerPreparedEventArgs e) => e.Container.Classes.Add("nav-item");

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        EndDrag(commit: false);
    }

    private void UpdateSelectionPill()
    {
        if (ViewModel is not { } viewModel)
            return;

        var selected = viewModel.SidebarSelection;
        var list = viewModel.NavItems.Contains(selected) ? NavListBox : FooterListBox;
        var item = list.ContainerFromItem(selected);
        var origin = item?.TranslatePoint(default, SidebarLayout);
        SelectionPill.IsVisible = origin is not null && !_isDragging;
        if (item is null || origin is not { } point)
            return;

        var top = point.Y + (item.Bounds.Height - SelectionPill.Height) / 2;
        Canvas.SetLeft(SelectionPill, point.X);
        if (Math.Abs(Canvas.GetTop(SelectionPill) - top) > 0.5 || double.IsNaN(Canvas.GetTop(SelectionPill)))
            Canvas.SetTop(SelectionPill, top);
    }

    private void NavListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Com o botão apertado, a navegação espera soltar: pode ser o começo de um arraste.
        if (_dragCandidate is not null && NavListBox.SelectedItem is NavItem pressed && pressed == _dragCandidate.DataContext)
            _pendingNavigation = pressed;
        else
            SelectFrom(NavListBox.SelectedItem);
    }

    private void FooterListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e) => SelectFrom(FooterListBox.SelectedItem);

    /// <summary>Uma lista só informa a seleção quando tem um item; a limpeza da outra lista (null) é ignorada.</summary>
    private void SelectFrom(object? selected)
    {
        if (ViewModel is { } viewModel && selected is NavItem item && item != viewModel.SidebarSelection)
            viewModel.SelectNav(item);
    }

    /// <summary>Botão direito na barra, como no UniGetUI: marca quais páginas ficam nela e restaura o padrão.</summary>
    private void ShowPinMenu(object? sender, ContextRequestedEventArgs e)
    {
        if (ViewModel is not { } viewModel || _isDragging)
            return;

        var flyout = new MenuFlyout();
        foreach (var item in viewModel.AvailablePages)
        {
            var shown = viewModel.NavItems.Contains(item);
            var entry = new MenuItem
            {
                Header = item.Title,
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = shown,
                IsEnabled = !shown || viewModel.NavItems.Count > 1,
            };
            entry.Click += (_, _) =>
            {
                if (shown)
                    viewModel.MovePageToMore(item);
                else
                    viewModel.PinPageToSidebar(item);
            };
            flyout.Items.Add(entry);
        }

        flyout.Items.Add(new Separator());
        var reset = new MenuItem { Header = Localizer.T("Restore navigation menu") };
        reset.Click += (_, _) => viewModel.ResetNavigationPages();
        flyout.Items.Add(reset);

        flyout.ShowAt(SidebarLayout, showAtPointer: true);
        e.Handled = true;
    }

    private void NavListBox_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragCandidate = null;
        _pendingNavigation = null;
        var properties = e.GetCurrentPoint(NavListBox).Properties;
        if (ItemAt(e.Source) is not { } item)
            return;

        // O botão direito só abre o menu; não troca de página.
        if (properties.IsRightButtonPressed)
            e.Handled = true;
        else if (properties.IsLeftButtonPressed)
        {
            _dragCandidate = item;
            _dragStart = e.GetPosition(DragSurface);
        }
    }

    private void NavListBox_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragCandidate is null)
            return;

        var moved = e.GetPosition(DragSurface) - _dragStart;
        if (!_isDragging)
        {
            if (!e.GetCurrentPoint(NavListBox).Properties.IsLeftButtonPressed)
            {
                AbandonPointerPress();
                return;
            }

            if ((Math.Abs(moved.X) < DragThreshold && Math.Abs(moved.Y) < DragThreshold) || !BeginDrag(_dragCandidate))
                return;

            _dragPointer = e.Pointer;
            e.Pointer.Capture(NavListBox);
        }

        TrackDropOnMorePage(e);
        UpdateDrag(moved.Y, _dropTargetIndex is null && IsOverMoreItem(e));
        e.Handled = true;
    }

    private void NavListBox_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isDragging)
        {
            _dragCandidate = null;
            if (_pendingNavigation is { } pending)
            {
                _pendingNavigation = null;
                ViewModel?.SelectNav(pending);
            }

            return;
        }

        TrackDropOnMorePage(e);
        UpdateDrag(e.GetPosition(DragSurface).Y - _dragStart.Y, _dropTargetIndex is null && IsOverMoreItem(e));
        EndDrag(commit: true);
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void TrackDropOnMorePage(PointerEventArgs e)
    {
        if (_dragTopLevel is null)
            return;

        _lastDragPoint = e.GetPosition(_dragTopLevel);
        RefreshMorePageTarget();
        _autoScroller ??= new EdgeAutoScroller(RefreshMorePageTarget);
        _autoScroller.Update(_dropTarget?.DropScrollViewer, _dragTopLevel, _lastDragPoint);

        if (_dropTargetIndex is null)
        {
            RemoveDragGhost();
            return;
        }

        if (_dragGhost is null && _dragItems[_dragFromIndex].DataContext is NavItem page)
            _dragGhost = DragGhost.Show(this, MoreView.CreateDragGhost(page, this, MoreView.TileSize), new Point(24, 24));
        _dragGhost?.Move(e);
    }

    private void RefreshMorePageTarget()
    {
        if (!_isDragging || _dragTopLevel is null)
            return;

        var target = NavigationDropTargets.At(_dragTopLevel, _lastDragPoint, this) as MoreView;
        if (!ReferenceEquals(target, _dropTarget))
            _dropTarget?.EndExternalDrop();
        _dropTarget = target;
        _dropTargetIndex = target?.UpdateExternalDrop(_lastDragPoint);
    }

    private void RemoveDragGhost()
    {
        _dragGhost?.Remove();
        _dragGhost = null;
    }

    private bool IsOverMoreItem(PointerEventArgs e)
        => MoreContainer is { IsEffectivelyVisible: true } more && new Rect(more.Bounds.Size).Contains(e.GetPosition(more));

    private bool BeginDrag(ListBoxItem item)
    {
        var items = ViewModel?.NavItems.Select(page => NavListBox.ContainerFromItem(page)).OfType<ListBoxItem>().ToArray() ?? [];
        var from = Array.IndexOf(items, item);
        var tops = items.Select(entry => entry.TranslatePoint(default, DragSurface)?.Y).ToArray();
        if (from < 0 || tops.Any(top => top is null))
        {
            _dragCandidate = null;
            return false;
        }

        _dragItems = items;
        _dragTops = [.. tops.Select(top => top!.Value)];
        _dragFromIndex = from;
        for (var i = 0; i < items.Length; i++)
        {
            var transform = new TranslateTransform();
            if (i != from)
                transform.Transitions = [new DoubleTransition { Property = TranslateTransform.YProperty, Duration = TimeSpan.FromMilliseconds(150), Easing = new CubicEaseOut() }];
            items[i].RenderTransform = transform;
        }

        _isDragging = true;
        _dragTargetIndex = from;
        _dragOverMore = false;
        DiscardPendingNavigation();
        _dragTopLevel = TopLevel.GetTopLevel(this);
        _dragTopLevel?.AddHandler(KeyDownEvent, DragTopLevel_KeyDown, RoutingStrategies.Tunnel);
        item.ZIndex = 1;
        item.Opacity = 0.85;
        SelectionPill.IsVisible = false;
        return true;
    }

    private void UpdateDrag(double offset, bool overMore)
    {
        var dragged = _dragItems[_dragFromIndex];
        var fromTop = _dragTops[_dragFromIndex];
        offset = Math.Clamp(offset, _dragTops[0] - fromTop, _dragTops[^1] - fromTop);
        var leavingSidebar = _dropTargetIndex is not null;
        ((TranslateTransform)dragged.RenderTransform!).Y = leavingSidebar ? 0d : offset;

        _dragOverMore = overMore;
        MoreContainer?.Classes.Set("drop-target", overMore);
        dragged.Opacity = leavingSidebar ? 0.35 : 0.85;

        var target = _dragFromIndex;
        if (!overMore && !leavingSidebar)
        {
            var draggedCenter = fromTop + offset + dragged.Bounds.Height / 2d;
            target = 0;
            for (var i = 0; i < _dragItems.Length; i++)
            {
                var center = _dragTops[i] + _dragItems[i].Bounds.Height / 2d;
                if ((i < _dragFromIndex && center < draggedCenter) || (i > _dragFromIndex && center <= draggedCenter))
                    target++;
            }
        }

        _dragTargetIndex = target;
        var pitch = dragged.Bounds.Height + dragged.Margin.Top + dragged.Margin.Bottom;
        for (var i = 0; i < _dragItems.Length; i++)
        {
            if (i == _dragFromIndex)
                continue;

            var shift = 0d;
            if (_dragFromIndex < target && i > _dragFromIndex && i <= target)
                shift = -pitch;
            else if (target < _dragFromIndex && i >= target && i < _dragFromIndex)
                shift = pitch;
            ((TranslateTransform)_dragItems[i].RenderTransform!).Y = shift;
        }
    }

    private void AbandonPointerPress()
    {
        _dragCandidate = null;
        DiscardPendingNavigation();
    }

    private void DiscardPendingNavigation()
    {
        if (_pendingNavigation is null || ViewModel is not { } viewModel)
            return;

        _pendingNavigation = null;
        NavListBox.SelectedItem = viewModel.NavItems.Contains(viewModel.SidebarSelection) ? viewModel.SidebarSelection : null;
    }

    private void EndDrag(bool commit)
    {
        if (!_isDragging)
        {
            AbandonPointerPress();
            return;
        }

        _dragCandidate = null;
        _isDragging = false;
        _dragTopLevel?.RemoveHandler(KeyDownEvent, DragTopLevel_KeyDown);
        _dragTopLevel = null;
        _dragPointer = null;

        var from = _dragFromIndex;
        var target = _dragTargetIndex;
        var page = _dragItems[from].DataContext as NavItem;
        var toMore = _dragOverMore;
        var morePageIndex = _dropTargetIndex;

        ResetDragVisuals();
        if (!commit || page is null)
            return;

        if (morePageIndex is not null || toMore)
            ViewModel?.MovePageToMore(page, morePageIndex);
        else if (target != from)
            MoveNavItem(page, target - from);
    }

    private void ResetDragVisuals()
    {
        MoreContainer?.Classes.Set("drop-target", false);
        _autoScroller?.Stop();
        _dropTarget?.EndExternalDrop();
        _dropTarget = null;
        _dropTargetIndex = null;
        RemoveDragGhost();
        foreach (var item in _dragItems)
        {
            item.RenderTransform = null;
            item.ZIndex = 0;
            item.Opacity = 1d;
        }

        _dragItems = [];
        _dragTops = [];
    }

    private void DragTopLevel_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Escape)
            return;

        var pointer = _dragPointer;
        EndDrag(commit: false);
        pointer?.Capture(null);
        e.Handled = true;
    }

    private void NavListBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Alt || e.Key is not (Key.Up or Key.Down) || _isDragging
            || ItemAt(e.Source)?.DataContext is not NavItem page)
            return;

        MoveNavItem(page, e.Key is Key.Up ? -1 : 1);
        NavListBox.UpdateLayout();
        NavListBox.ContainerFromItem(page)?.Focus(NavigationMethod.Directional);
        e.Handled = true;
    }

    private void MoveNavItem(NavItem page, int offset)
    {
        if (ViewModel is not { } viewModel)
            return;

        var pages = viewModel.NavItems.ToList();
        var from = pages.IndexOf(page);
        var target = Math.Clamp(from + offset, 0, pages.Count - 1);
        if (from < 0 || target == from)
            return;

        pages.RemoveAt(from);
        pages.Insert(target, page);
        viewModel.ReorderNavigationPages(pages);
    }

    public int? UpdateExternalDrop(Point pointInTopLevel)
    {
        if (ViewModel is not { } viewModel
            || TopLevel.GetTopLevel(this) is not { } topLevel
            || !IsEffectivelyVisible
            || topLevel.TranslatePoint(pointInTopLevel, NavListBox) is not { } inList
            || !new Rect(NavListBox.Bounds.Size).Contains(inList))
        {
            EndExternalDrop();
            return null;
        }

        var items = viewModel.NavItems.Select(page => NavListBox.ContainerFromItem(page)).OfType<Control>().ToArray();
        if (items.Length == 0)
            return 0;

        var index = items.Count(item => item.TranslatePoint(new Point(0, item.Bounds.Height / 2d), NavListBox) is { } center && center.Y < inList.Y);
        var anchor = index < items.Length ? items[index] : items[^1];
        var origin = anchor.TranslatePoint(new Point(0, index < items.Length ? 0 : anchor.Bounds.Height), SidebarLayout) ?? default;
        Canvas.SetLeft(ExternalDropIndicator, origin.X + 4d);
        Canvas.SetTop(ExternalDropIndicator, origin.Y - 1d);
        ExternalDropIndicator.Width = Math.Max(0d, anchor.Bounds.Width - 8d);
        ExternalDropIndicator.IsVisible = true;
        return index;
    }

    public void EndExternalDrop() => ExternalDropIndicator.IsVisible = false;

    public ScrollViewer? DropScrollViewer => NavListBox.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
}
