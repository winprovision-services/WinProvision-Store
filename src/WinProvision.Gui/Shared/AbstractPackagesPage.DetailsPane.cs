// Port adaptado de UniGetUI.Avalonia (MIT) — Copyright (c) 2025 Martí Climent.
// Removidos: PackageDetailsWindow (vem no BLOCO-34) e persistência em Settings.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared;

public abstract partial class AbstractPackagesPage : IDetailsPaneHost
{
    private const double DefaultDetailsPaneWidth = 400;
    private const double MinDetailsPaneWidth = 320;
    private const double MinListWidthBesideDetails = 420;
    private const double DetailsSplitterWidth = 12;
    private static readonly TimeSpan DetailsSelectionDelay = TimeSpan.FromMilliseconds(250);

    private readonly DispatcherTimer _detailsSelectionTimer = new() { Interval = DetailsSelectionDelay };
    private double _detailsPaneWidth = DefaultDetailsPaneWidth;
    private bool _isDetailsPaneOpen;
    private bool _isDetailsPaneShown;
    private bool _syncingDetailsToggle;

    /// <summary>Páginas que têm painel de detalhes sobrescrevem isto (ex.: BLOCO-34).</summary>
    protected virtual bool SupportsDetailsPane => false;

    /// <summary>Cria a visão de detalhes do pacote. Nulo = sem detalhes para este pacote.</summary>
    protected virtual Control? CreateDetailsPaneView(PackageRow package) => null;

    public bool CanToggleDetailsPane => SupportsDetailsPane;

    public void ToggleDetailsPane()
    {
        if (CanToggleDetailsPane)
            SetDetailsPaneOpen(!_isDetailsPaneOpen);
    }

    private static string DetailsToggleTooltip =>
        $"{T("Details panel")} ({(OperatingSystem.IsMacOS() ? "Cmd+Shift+I" : "Ctrl+Shift+D")})";

    private void InitializeDetailsPane()
    {
        if (!SupportsDetailsPane) return;

        DetailsToggleContainer.IsVisible = true;
        SyncDetailsToggle();
        ToggleDetailsButton.IsCheckedChanged += (_, _) =>
        {
            if (_syncingDetailsToggle) return;
            SetDetailsPaneOpen(ToggleDetailsButton.IsChecked == true);
        };
        CloseDetailsPaneButton.Click += (_, _) => SetDetailsPaneOpen(false);
        ToolTip.SetTip(CloseDetailsPaneButton, T("Close"));

        if (PackageList.ContextMenu is { } contextMenu)
        {
            var toggleItem = new MenuItem();
            toggleItem.Click += (_, _) => ToggleDetailsPane();
            contextMenu.Items.Add(new Separator());
            contextMenu.Items.Add(toggleItem);
            contextMenu.Opening += (_, _) =>
                toggleItem.Header = ShortcutHeader(
                    _isDetailsPaneOpen ? T("Hide details panel") : T("Show details panel"),
                    DetailsShortcut);
        }

        _detailsSelectionTimer.Tick += (_, _) =>
        {
            _detailsSelectionTimer.Stop();
            RefreshDetailsPaneContent();
        };
        PackageList.SelectionChanged += (_, _) => ScheduleDetailsPaneRefresh();
        ViewModel.FilteredPackages.SelectionStateChanged += (_, _) => ScheduleDetailsPaneRefresh();
        foreach (var cards in new Control[] { GridViewItems, IconsViewItems })
        {
            cards.AddHandler(PointerPressedEvent, OnCardInteraction, RoutingStrategies.Tunnel);
            cards.AddHandler(GotFocusEvent, OnCardInteraction);
        }

        DetailsSplitter.DragCompleted += (_, _) =>
        {
            double width = FilteringPanel.ColumnDefinitions[4].ActualWidth;
            if (width >= MinDetailsPaneWidth) _detailsPaneWidth = width;
        };

        UpdateDetailsPaneLayout();
    }

    private void OnCardInteraction(object? sender, RoutedEventArgs e)
    {
        if (e.Source is StyledElement { DataContext: PackageWrapper wrapper } && !ReferenceEquals(PackageList.SelectedItem, wrapper))
            PackageList.SelectedItem = wrapper;
    }

    private void ScheduleDetailsPaneRefresh()
    {
        if (!_isDetailsPaneShown) return;
        _detailsSelectionTimer.Stop();
        _detailsSelectionTimer.Start();
    }

    private void SetDetailsPaneOpen(bool open)
    {
        _isDetailsPaneOpen = open;
        SyncDetailsToggle();
        UpdateDetailsPaneLayout();
    }

    private void SyncDetailsToggle()
    {
        _syncingDetailsToggle = true;
        ToggleDetailsButton.IsChecked = _isDetailsPaneOpen;
        _syncingDetailsToggle = false;
    }

    private double AvailableDetailsPaneWidth()
    {
        double total = FilteringPanel.Bounds.Width;
        if (total <= 0) return 0;

        double filterWidth = !_isOverlayMode && ViewModel.IsFilterPaneOpen ? _savedFilterPaneWidth + 12 : 0;
        return total - filterWidth - DetailsSplitterWidth - MinListWidthBesideDetails;
    }

    private void UpdateDetailsPaneLayout()
    {
        if (!SupportsDetailsPane || FilteringPanel.ColumnDefinitions.Count < 5) return;

        double available = AvailableDetailsPaneWidth();
        bool fits = available >= MinDetailsPaneWidth;
        bool show = _isDetailsPaneOpen && fits;

        ToolTip.SetTip(ToggleDetailsButton, _isDetailsPaneOpen && !fits
            ? T("Make the window wider to show package details here")
            : DetailsToggleTooltip);

        var listColumn = FilteringPanel.ColumnDefinitions[2];
        var splitterColumn = FilteringPanel.ColumnDefinitions[3];
        var paneColumn = FilteringPanel.ColumnDefinitions[4];
        if (show)
        {
            listColumn.MinWidth = MinListWidthBesideDetails;
            paneColumn.MinWidth = MinDetailsPaneWidth;
            paneColumn.Width = new GridLength(Math.Min(_detailsPaneWidth, available));
            splitterColumn.Width = new GridLength(DetailsSplitterWidth);
        }
        else
        {
            listColumn.MinWidth = 0;
            paneColumn.MinWidth = 0;
            paneColumn.Width = new GridLength(0);
            splitterColumn.Width = new GridLength(0);
        }

        DetailsSplitter.IsVisible = show;
        DetailsPane.IsVisible = show;

        if (show == _isDetailsPaneShown) return;
        _isDetailsPaneShown = show;
        if (show)
            RefreshDetailsPaneContent();
        else
            ClearDetailsPaneContent();
    }

    private void RefreshDetailsPaneContent()
    {
        if (!_isDetailsPaneShown) return;

        var package = SelectedItem;
        if (package is null)
        {
            ClearDetailsPaneContent();
            return;
        }

        var view = CreateDetailsPaneView(package);
        if (view is null)
        {
            ClearDetailsPaneContent();
            return;
        }

        DetailsPaneHost.Content = view;
        DetailsPanePlaceholder.IsVisible = false;
    }

    private void ClearDetailsPaneContent()
    {
        _detailsSelectionTimer.Stop();
        DetailsPaneHost.Content = null;
        DetailsPanePlaceholder.IsVisible = true;
    }
}
