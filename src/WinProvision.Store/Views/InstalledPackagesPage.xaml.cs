using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WinProvision.Store.ViewModels;
using WinProvision.Store.Services;
using WinProvision.Core.Models;
using WinProvision.Core.Services;

namespace WinProvision.Store.Views;

public sealed partial class InstalledPackagesPage : Page
{
    private Task? _load;
    private ContentDialog? _uninstallOptionsDialog;
    private ContentDialog? _ignoredUpdatesDialog;
    private bool _copySubscribed;

    public InstalledPackagesViewModel ViewModel { get; }
    public InstalledPackageScreenProvider ScreenProvider { get; }
    public Task InitialContentReady => _load ?? Task.CompletedTask;
    internal ContentDialog? UninstallOptionsDialog => _uninstallOptionsDialog;

    public InstalledPackagesPage(InstalledPackagesViewModel viewModel, PackageScreenProviderRegistry registry)
    {
        ViewModel = viewModel;
        ScreenProvider = (InstalledPackageScreenProvider)registry.Resolve(PackageScreenCatalog.Default.Get("installed"));
        InitializeComponent();
        ScreenProvider.PresentationActionRequested += HandlePresentationAction;
    }

    private string Text(string key) => ViewModel.Text(key);

    private void Page_CopyChanged(object? sender, EventArgs e)
    {
        void Refresh()
        {
            if (_ignoredUpdatesDialog is not null)
            {
                _ignoredUpdatesDialog.Title = Text("updates.dialog.ignored.title");
                _ignoredUpdatesDialog.CloseButtonText = ViewModel.CopyProvider.Get(new("common.close"));
                _ignoredUpdatesDialog.Content = CreateIgnoredUpdatesContent();
            }
            if (_uninstallOptionsDialog is not null)
            {
                _uninstallOptionsDialog.Title = Text("installed.dialog.uninstallOptions.title");
                _uninstallOptionsDialog.CloseButtonText = ViewModel.CopyProvider.Get(new("common.close"));
                _uninstallOptionsDialog.Content = new TextBlock
                {
                    Text = Text("installed.dialog.uninstallOptions.description"),
                    TextWrapping = TextWrapping.Wrap
                };
            }
        }
        if (DispatcherQueue.HasThreadAccess) Refresh();
        else DispatcherQueue.TryEnqueue(Refresh);
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_copySubscribed)
        {
            ViewModel.CopyProvider.Changed += Page_CopyChanged;
            _copySubscribed = true;
        }
        if (ViewModel.Packages.Count == 0)
        {
            _load = ScreenProvider.RefreshCommand.ExecuteAsync(null);
            await _load;
        }
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        if (_copySubscribed)
        {
            ViewModel.CopyProvider.Changed -= Page_CopyChanged;
            _copySubscribed = false;
        }
        ScreenProvider.PresentationActionRequested -= HandlePresentationAction;
        CloseIgnoredOverlay();
        _uninstallOptionsDialog?.Hide();
    }

    private async void HandlePresentationAction(string actionId)
    {
        try
        {
            if (actionId == "showIgnored") ShowIgnoredUpdates();
            else if (actionId == "uninstallOptions") await ShowUninstallOptionsAsync();
        }
        catch (Exception exception)
        {
            ViewModel.Status = Text("operation.failed");
            WinProvisionLog.Warning(exception, "InstalledPackagesPage.HandlePresentationAction");
        }
    }

    internal async void ShowIgnoredUpdates()
    {
        if (_ignoredUpdatesDialog is not null) return;
        ViewModel.RefreshIgnoredUpdates();
        _ignoredUpdatesDialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Text("updates.dialog.ignored.title"),
            Content = CreateIgnoredUpdatesContent(),
            CloseButtonText = ViewModel.CopyProvider.Get(new("common.close")),
            DefaultButton = ContentDialogButton.Close
        };
        try { await ContentDialogCoordinator.ShowAsync(_ignoredUpdatesDialog); }
        catch (Exception exception)
        {
            ViewModel.Status = Text("operation.failed");
            WinProvisionLog.Warning(exception, "InstalledPackagesPage.ShowIgnoredUpdates");
        }
        finally { _ignoredUpdatesDialog = null; }
    }

    private UIElement CreateIgnoredUpdatesContent()
    {
        var content = new StackPanel { Spacing = 8, MaxWidth = 520 };
        if (ViewModel.IgnoredUpdates.Count == 0)
        {
            content.Children.Add(new TextBlock
            {
                Text = Text("updates.dialog.ignored.empty"),
                Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
                TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            foreach (var entry in ViewModel.IgnoredUpdates.ToArray())
            {
                var row = new Grid { ColumnSpacing = 12, Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock
                {
                    Text = $"{entry.AppId}  ·  {entry.Version}",
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                var restore = new Button { Content = Text("updates.dialog.restore"), Tag = entry };
                restore.Click += (_, _) =>
                {
                    if (restore.Tag is IgnoredUpdateEntry ignored) ViewModel.RestoreIgnored(ignored);
                    ViewModel.RefreshIgnoredUpdates();
                    if (_ignoredUpdatesDialog is not null)
                        _ignoredUpdatesDialog.Content = new ScrollViewer { Content = CreateIgnoredUpdatesContent(), MaxHeight = 400, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                };
                Grid.SetColumn(restore, 1);
                row.Children.Add(restore);
                content.Children.Add(row);
            }
        }
        var restoreAll = new Button { Content = Text("updates.dialog.ignored.restoreAll"), HorizontalAlignment = HorizontalAlignment.Left };
        restoreAll.Click += (_, _) =>
        {
            ViewModel.RestoreAllIgnored();
            CloseIgnoredOverlay();
        };
        content.Children.Add(restoreAll);
        return new ScrollViewer { Content = content, MaxHeight = 400, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    internal void CloseIgnoredOverlay()
    {
        _ignoredUpdatesDialog?.Hide();
        _ignoredUpdatesDialog = null;
    }

    private async Task ShowUninstallOptionsAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Text("installed.dialog.uninstallOptions.title"),
            Content = new TextBlock
            {
                Text = Text("installed.dialog.uninstallOptions.description"),
                TextWrapping = TextWrapping.Wrap
            },
            CloseButtonText = ViewModel.CopyProvider.Get(new("common.close")),
            DefaultButton = ContentDialogButton.Close
        };
        _uninstallOptionsDialog = dialog;
        try { await ContentDialogCoordinator.ShowAsync(dialog); }
        finally { _uninstallOptionsDialog = null; }
    }
}
