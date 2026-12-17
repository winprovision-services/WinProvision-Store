// Porte adaptado de UniGetUI.Avalonia.Views.MainWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// Mantém apenas o comportamento de janela do Windows (arrastar, minimizar, maximizar, fechar) e
// trata os cliques do painel de operações. O restante do code-behind do UniGetUI
// depende de serviços do UniGetUI.Core e não é portado nesta etapa.
using WinProvision.Platform.Localization;
using System.Diagnostics;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Orchestration;
using WinProvision.Core.Storage;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Features.Manual;
using System.IO;
using Avalonia.Platform.Storage;
using WinProvision.Gui.Features.Extensions.AgentSkills;
using WinProvision.Gui.Features.Extensions.Drivers;
using WinProvision.Gui.Features.Extensions.Git;
using WinProvision.Gui.Features.Extensions.Updates;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using WinProvision.Gui.Shared.Extensions;
using WinProvision.Gui.Shared;
using Avalonia.VisualTree;
using WinProvision.Gui.Features.History;
using WinProvision.Gui.Features.Bundles;
using WinProvision.Gui.Features.Discover;
using WinProvision.Gui.Features.Installed;
using WinProvision.Gui.Features.Lan;
using WinProvision.Gui.Features.Logs;
using WinProvision.Gui.Features.More;
using WinProvision.Gui.Features.Office;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Features.Managers;
using WinProvision.Gui.Features.Provisioning;
using WinProvision.Gui.Features.Settings;
using WinProvision.Gui.Features.Updates;

namespace WinProvision.Gui.Shell;

public partial class MainWindow : Window
{
    public MainWindow(
        DiscoverSoftwarePage discoverPage,
        UpdatesSoftwarePage updatesPage,
        InstalledSoftwarePage installedPage,
        BundlesSoftwarePage bundlesPage,
        ProvisioningView provisioningPage,
        ManagersView managersPage,
        LanView lanPage,
        LogsView logsPage,
        SettingsView settingsPage,
        HistoryView historyPage,
        WindowsUpdatesView windowsUpdatePage,
        DriversView driversPage,
        GitRepositoriesView gitRepositoriesPage,
        AgentSkillsView agentSkillsPage,
        MoreView morePage,
        OfficeView officePage)
    {
        InitializeComponent();
        DataContextChanged += (_, _) => RegisterSearch();
        DiscoverPageHost.Content = discoverPage;
        UpdatesPageHost.Content = updatesPage;
        InstalledPageHost.Content = installedPage;
        BundlesPageHost.Content = bundlesPage;
        ProvisioningPageHost.Content = provisioningPage;
        ManagersPageHost.Content = managersPage;
        LanPageHost.Content = lanPage;
        LogsPageHost.Content = logsPage;
        WindowsUpdatePageHost.Content = windowsUpdatePage;
        DriversPageHost.Content = driversPage;
        GitRepositoriesPageHost.Content = gitRepositoriesPage;
        AgentSkillsPageHost.Content = agentSkillsPage;
        SettingsPageHost.Content = settingsPage;
        MorePageHost.Content = morePage;
        OfficePageHost.Content = officePage;

        HistoryPageHost.Content = historyPage;

        // Busca por página: cada uma entrega a sua; a caixa da barra de título é uma só.
        _searchPages =
        [
            (NavKeys.Discover, discoverPage),
            (NavKeys.Updates, updatesPage),
            (NavKeys.Installed, installedPage),
            (NavKeys.Bundles, bundlesPage),
            (NavKeys.Office, officePage.Model.Search),
            (NavKeys.History, historyPage.Search),
            (NavKeys.Logs, logsPage.Search),
            (NavKeys.Managers, managersPage.Search),
            (NavKeys.Settings, settingsPage.Search),
            (NavKeys.WindowsUpdate, SearchOf(windowsUpdatePage)),
            (NavKeys.Drivers, SearchOf(driversPage)),
            (NavKeys.GitRepositories, SearchOf(gitRepositoriesPage)),
            (NavKeys.AgentSkills, SearchOf(agentSkillsPage)),
            (NavKeys.Lan, SearchOf(lanPage)),
            (NavKeys.Provisioning, SearchOf(provisioningPage)),
            (NavKeys.More, morePage.Search),
        ];
        foreach (var page in new AbstractPackagesPage[] { discoverPage, updatesPage, installedPage, bundlesPage })
            page.SearchFocusRequested += FocusSearchBox;

        this.GetObservable(BoundsProperty).SubscribeTo(bounds =>
        {
            if (bounds.Width > 0 && DataContext is MainWindowViewModel viewModel)
                viewModel.WindowWidth = bounds.Width;
        });
        TitleBarGrid.GetObservable(BoundsProperty).SubscribeTo(_ => LayoutTitleBarSearch());
        BackButton.GetObservable(IsVisibleProperty).SubscribeTo(_ => LayoutTitleBarSearch());
        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);

        var discover = discoverPage.ViewModel;
        discover.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(discover.IsLoading) && DataContext is MainWindowViewModel viewModel)
                viewModel.Item(NavKeys.Discover).IsLoading = discover.IsLoading;
        };
    }

    private static ISearchBoxPage SearchOf(Control page) => ((ExtensionPageViewModelBase)page.DataContext!).Search;

    private readonly (string Key, ISearchBoxPage Page)[] _searchPages;
    private MainWindowViewModel? _searchHost;

    private void RegisterSearch()
    {
        if (DataContext is not MainWindowViewModel viewModel || ReferenceEquals(_searchHost, viewModel))
            return;

        _searchHost = viewModel;
        foreach (var (key, page) in _searchPages)
            viewModel.RegisterSearchPage(key, page);
    }

    private void FocusSearchBox()
    {
        GlobalSearchBox.Focus();
        GlobalSearchBox.CaretIndex = GlobalSearchBox.Text?.Length ?? 0;
    }

    private const double SearchTextWidth = 320;
    private const double SearchButtonWidth = 38;
    private const double SearchCentreOffset = 40;
    private const double SearchMinWidth = 120;

    // Porte de SetupTitleBarSearchLayout: centraliza a busca e a encolhe antes de invadir o título.
    private void LayoutTitleBarSearch()
    {
        var width = TitleBarGrid.Bounds.Width;
        if (width <= 0)
            return;

        const double chrome = SearchButtonWidth + 2;
        const double naturalWidth = SearchTextWidth + chrome;
        var gap = HamburgerPanel.Margin.Right;
        var leading = HamburgerPanel.Margin.Left + SidebarToggleButton.Width + HamburgerPanel.Spacing
            + (BackButton.IsVisible ? BackButton.Width + HamburgerPanel.Spacing : 0);
        var trailing = width - WindowButtons.Bounds.Width - gap;

        TitleBarTextBlock.Measure(Size.Infinity);
        var left = Math.Max((width - SearchCentreOffset - naturalWidth) / 2, leading + TitleBarTextBlock.DesiredSize.Width + gap);
        var searchWidth = Math.Clamp(trailing - left, SearchMinWidth, naturalWidth);
        left = Math.Max(0, Math.Min(left, trailing - searchWidth));

        Grid.SetColumn(GlobalSearchContainer, 0);
        Grid.SetColumnSpan(GlobalSearchContainer, 3);
        GlobalSearchContainer.HorizontalAlignment = HorizontalAlignment.Left;
        GlobalSearchContainer.Margin = new Thickness(left, 0, 0, 0);
        GlobalSearchContainer.Width = searchWidth;
        GlobalSearchGrid.ColumnDefinitions[0].Width = new GridLength(searchWidth - chrome);
        TitleBarTextBlock.MaxWidth = Math.Max(0, left - gap - leading);
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            GlobalSearchBox.Focus();
            GlobalSearchBox.SelectAll();
            e.Handled = true;
        }
    }

    private void FlyoutDismiss_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
            viewModel.IsNavExpanded = false;
    }

    /// <summary>Clique no cartão (fora dos botões) abre a saída da operação.</summary>
    private void OperationCard_Tapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is not null)
            return;

        if ((sender as Control)?.DataContext is OperationItemViewModel item)
            _ = OperationLogDialog.ShowAsync(this, item.Run);
    }

    private void OperationOutput_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is OperationItemViewModel item)
            _ = OperationLogDialog.ShowAsync(this, item.Run);
    }

    private void OperationMore_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: OperationItemViewModel item } button
            || DataContext is not MainWindowViewModel viewModel)
            return;

        var flyout = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedRight };
        flyout.Items.Add(OperationMenu.Item(Localizer.T("View output"), "document_search_20_regular.svg",
            () => _ = OperationLogDialog.ShowAsync(this, item.Run)));
        void Add(string header, string icon, Action action) => flyout.Items.Add(OperationMenu.Item(header, icon, action));

        if (item.IsQueued)
        {
            Add(Localizer.T("Run now"), "arrow_repeat_all_16_regular.svg", () => viewModel.RunNow(item));
            Add(Localizer.T("Run next"), "arrow_repeat_all_16_regular.svg", () => viewModel.RunNext(item));
            Add(Localizer.T("Run last"), "arrow_undo_16_regular.svg", () => viewModel.RunLast(item));
        }

        if (!item.IsFinished)
        {
            Add(Localizer.T("Cancel"), "dismiss_16_regular.svg", item.Run.Cancel);
        }
        else if (item.Run.DownloadDirectory is { } directory)
        {
            if (item.IsSucceeded)
                Add(Localizer.T("Open folder"), "document_search_20_regular.svg", () => _ = Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(directory)));
            else
                Add(Localizer.T("Try again"), "arrow_repeat_all_16_regular.svg", () => viewModel.Retry(item, RetryMode.Retry));
            if (item.IsFailed && item.Run.Result is { } failure && OperationDiagnostics.IsHashMismatch(failure))
                Add(Localizer.T("Try without hash check"), "arrow_repeat_all_16_regular.svg", () => viewModel.Retry(item, RetryMode.SkipHashCheck));
        }
        else if (!item.IsSucceeded && item.Run.Install is not null | item.Run.Uninstall is not null)
        {
            var run = item.Run;
            Add(Localizer.T("Try again"), "arrow_repeat_all_16_regular.svg", () => viewModel.Retry(item, RetryMode.Retry));
            if (run.LockingProcesses.Count > 0)
                Add(Localizer.T("Close programs and try again"), "dismiss_16_regular.svg",
                    () => viewModel.Retry(item, RetryMode.CloseLockingProcesses));
            Add(Localizer.T("Try as administrator"), "arrow_repeat_all_16_regular.svg",
                () => viewModel.Retry(item, RetryMode.AsAdministrator));
            Add(Localizer.T("Try in interactive mode"), "arrow_repeat_all_16_regular.svg",
                () => viewModel.Retry(item, RetryMode.Interactive));
            if (run.Install is { SkipHashCheck: false } && run.Result is { } result && OperationDiagnostics.IsHashMismatch(result))
                Add(Localizer.T("Try without hash check"), "arrow_repeat_all_16_regular.svg",
                    () => viewModel.Retry(item, RetryMode.SkipHashCheck));
            if (item.IsFailed && viewModel.RetryAfterRestart is { } store)
                Add(store.IsQueued(run.Identity) ? Localizer.T("Don't try after restart") : Localizer.T("Try after restarting the computer"),
                    "arrow_repeat_all_16_regular.svg", () => viewModel.ToggleRetryAfterRestart(item));
        }

        if (item.Run.Action is "install" or "upgrade" or "uninstall")
            AddPackageItems(flyout, viewModel, item.Run);

        flyout.ShowAt(button);
    }

    /// <summary>Itens do pacote no menu do cartão: detalhes, opções, pasta e ignorar atualizações.</summary>
    private void AddPackageItems(MenuFlyout flyout, MainWindowViewModel viewModel, OperationRun run)
    {
        var orchestrator = viewModel.Orchestrator;
        var row = new PackageRow(run.Identity, run.Description.Name, run.Description.VersionBefore ?? "", run.Description.VersionAfter);
        var (role, kind) = run.Action switch
        {
            "upgrade" => (PackageDetailsRole.Update, ManualOperationKind.Update),
            "uninstall" => (PackageDetailsRole.Uninstall, ManualOperationKind.Uninstall),
            _ => (PackageDetailsRole.Install, ManualOperationKind.Install),
        };

        flyout.Items.Add(new Separator());
        flyout.Items.Add(OperationMenu.Item(Localizer.T("Package details"), "document_search_20_regular.svg",
            () => _ = PackageDetailsDialog.ShowAsync(this, row,
                new PackageDetailsActions(role, ShowInstallOptions: false, RunMainAction: null, LoadDetails: orchestrator.GetDetailsAsync))));
        flyout.Items.Add(OperationMenu.Item(Localizer.T("Installation options"), "document_search_20_regular.svg",
            () => _ = InstallOptionsDialog.ShowAsync(this, row, proceedLabel: null, kind: kind)));
        flyout.Items.Add(OperationMenu.Item(Localizer.T("Open install location"), "document_search_20_regular.svg", async () =>
        {
            var folder = await orchestrator.GetInstallLocationAsync(row.Identity, row.Name, row.Version);
            if (folder is null)
                await MessageDialog.ShowAsync(this, row.Name, Localizer.T("Could not find where the package is installed."));
            else
                await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));
        }));

        if (run.Action == "upgrade" && run.State == OperationRunState.Failed && viewModel.IgnoredUpdates is { } ignored)
        {
            flyout.Items.Add(OperationMenu.Item(Localizer.T("Ignore updates for this package"), "dismiss_16_regular.svg", async () =>
            {
                try
                {
                    ignored.Set([new IgnoredUpdate(IgnoredUpdatesStore.KeyFor(row.Identity.ProviderId, row.Identity.Source, row.Id),
                        row.Name, row.Id, row.Identity.Source ?? row.Identity.ProviderId, IgnoredUpdatesStore.AllVersions)]);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await MessageDialog.ShowAsync(this, row.Name, Localizer.T("Could not save: ") + ex.Message);
                }
            }));
        }
    }

    private async void Restart_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { PendingReboots: { } store })
            return;

        var names = string.Join("\n", store.Pending.Select(entry => "• " + entry.Name));
        if (await MessageDialog.ShowAsync(this, Localizer.T("Restart the computer?"),
            Localizer.T("These packages only finish after restarting:") + "\n" + names + "\n\n" + Localizer.T("Save your work before continuing."),
            Localizer.T("Restart now")))
        {
            using var process = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });
        }
    }

    private void GlobalSearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        SubmitGlobalSearch();
        e.Handled = true;
    }

    private void GlobalSearchButton_Click(object? sender, RoutedEventArgs e) => SubmitGlobalSearch();

    /// <summary>O X limpa o texto da busca global e devolve o foco à caixa.</summary>
    private void GlobalSearchClearButton_Click(object? sender, RoutedEventArgs e)
    {
        GlobalSearchBox.Text = "";
        GlobalSearchBox.Focus();
    }

    /// <summary>Mostra o X só enquanto a busca global tiver texto.</summary>
    private void GlobalSearchBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        GlobalSearchClearButton.IsVisible = !string.IsNullOrEmpty(GlobalSearchBox.Text);
    }

    private void SubmitGlobalSearch() => (DataContext as MainWindowViewModel)?.SubmitGlobalSearch();

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount == 1 && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void MinimizeButton_Click(object? sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object? sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
        => Close();
}
