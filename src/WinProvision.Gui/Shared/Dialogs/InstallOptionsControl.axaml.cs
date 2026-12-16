// Porte de UniGetUI.Avalonia/Views/DialogPages/InstallOptionsControl.axaml.cs — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WinProvision.Gui.Features.Manual;

namespace WinProvision.Gui.Shared.Dialogs;

public partial class InstallOptionsControl : UserControl
{
    private const double TabScrollStep = 160d;
    private bool _tabHeaderLayoutUpdateQueued;

    private InstallOptionsViewModel ViewModel => (InstallOptionsViewModel)DataContext!;

    public InstallOptionsControl()
    {
        AvaloniaXamlLoader.Load(this);

        var tabs = this.FindControl<TabControl>("InstallOptionsTabs")!;
        AttachedToVisualTree += (_, _) => QueueTabHeaderLayoutUpdate(tabs);
        tabs.SizeChanged += (_, _) => QueueTabHeaderLayoutUpdate(tabs);
    }

    private void PreviousTabButton_Click(object? sender, RoutedEventArgs e) => ScrollTabHeaders(sender as Control, -TabScrollStep);

    private void NextTabButton_Click(object? sender, RoutedEventArgs e) => ScrollTabHeaders(sender as Control, TabScrollStep);

    private static void ScrollTabHeaders(Control? source, double delta)
    {
        var tabControl = source?.FindAncestorOfType<TabControl>();
        var scrollViewer = FindTabHeadersScrollViewer(tabControl);
        if (tabControl is null || scrollViewer is null)
            return;

        var maximum = Math.Max(0d, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
        scrollViewer.Offset = new Vector(Math.Clamp(scrollViewer.Offset.X + delta, 0d, maximum), scrollViewer.Offset.Y);
        UpdateTabScrollButtons(tabControl);
    }

    private void InstallOptionsTabs_LayoutUpdated(object? sender, EventArgs e)
    {
        if (sender is TabControl tabControl)
            QueueTabHeaderLayoutUpdate(tabControl);
    }

    private void QueueTabHeaderLayoutUpdate(TabControl tabControl)
    {
        if (_tabHeaderLayoutUpdateQueued)
            return;

        _tabHeaderLayoutUpdateQueued = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _tabHeaderLayoutUpdateQueued = false;
                UpdateTabScrollButtons(tabControl);
            },
            DispatcherPriority.Render);
    }

    private static ScrollViewer? FindTabHeadersScrollViewer(TabControl? tabControl) =>
        tabControl?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(viewer => viewer.Name == "TabHeadersScrollViewer");

    private static void UpdateTabScrollButtons(TabControl tabControl)
    {
        var scrollViewer = FindTabHeadersScrollViewer(tabControl);
        if (scrollViewer?.Parent is not Grid headerGrid)
            return;

        var previous = headerGrid.Children.OfType<Button>().FirstOrDefault(button => button.Name == "PreviousTabButton");
        var next = headerGrid.Children.OfType<Button>().FirstOrDefault(button => button.Name == "NextTabButton");
        if (previous is null || next is null)
            return;

        AutomationProperties.SetName(previous, "Rolar a lista de abas para trás");
        AutomationProperties.SetName(next, "Rolar a lista de abas para a frente");

        // Compara com a largura total: a área reduzida pelas setas manteria as setas sempre visíveis.
        var hasOverflow = scrollViewer.Extent.Width > headerGrid.Bounds.Width + 0.5;
        previous.IsVisible = next.IsVisible = hasOverflow;
        if (!hasOverflow)
        {
            previous.IsEnabled = next.IsEnabled = false;
            if (scrollViewer.Offset.X != 0)
                scrollViewer.Offset = new Vector(0, scrollViewer.Offset.Y);
            return;
        }

        var maximum = Math.Max(0d, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
        previous.IsEnabled = scrollViewer.Offset.X > 0.5;
        next.IsEnabled = scrollViewer.Offset.X < maximum - 0.5;
    }

    private async void SelectDir_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
            return;

        var results = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        if (results is [{ } folder])
            ViewModel.LocationText = folder.TryGetLocalPath() ?? folder.Name;
    }

    private void KillProcessBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.OemComma)
        {
            e.Handled = true;
            ViewModel.AddKillProcessCommand.Execute(null);
        }
    }

    private void Manual_Click(object? sender, RoutedEventArgs e) =>
        _ = ManualOperations.LaunchAsync(this, ViewModel.Package, ViewModel.Effective(), ViewModel.Operation);
}
