// Porte adaptado de UniGetUI.Avalonia.Views.MainWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// Mantém apenas o comportamento de janela do Windows (arrastar, minimizar, maximizar, fechar) e
// trata os cliques do painel de operações. O restante do code-behind do UniGetUI
// depende de serviços do UniGetUI.Core e não é portado nesta etapa.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using WinProvision.Gui.Features.History;
using WinProvision.Gui.Features.Bundles;
using WinProvision.Gui.Features.Discover;
using WinProvision.Gui.Features.Installed;
using WinProvision.Gui.Features.Lan;
using WinProvision.Gui.Features.Logs;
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
        HistoryView historyPage)
    {
        InitializeComponent();
        DiscoverPageHost.Content = discoverPage;
        UpdatesPageHost.Content = updatesPage;
        InstalledPageHost.Content = installedPage;
        BundlesPageHost.Content = bundlesPage;
        ProvisioningPageHost.Content = provisioningPage;
        ManagersPageHost.Content = managersPage;
        LanPageHost.Content = lanPage;
        LogsPageHost.Content = logsPage;
        SettingsPageHost.Content = settingsPage;

        HistoryPageHost.Content = historyPage;
        _historyPage = historyPage;
    }

    private readonly HistoryView _historyPage;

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
        flyout.Items.Add(OperationMenu.Item("Ver saída", "document_search_20_regular.svg",
            () => _ = OperationLogDialog.ShowAsync(this, item.Run)));
        if (item.IsFailed)
        {
            flyout.Items.Add(OperationMenu.Item("Tentar novamente", "arrow_repeat_all_16_regular.svg",
                () => viewModel.Retry(item, interactive: false)));
            flyout.Items.Add(OperationMenu.Item("Tentar de modo interativo", "arrow_repeat_all_16_regular.svg",
                () => viewModel.Retry(item, interactive: true)));
        }

        flyout.ShowAt(button);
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
        // No histórico, como no UniGetUI, a busca global filtra a lista enquanto se digita.
        if (DataContext is MainWindowViewModel { IsHistorySelected: true }
            && _historyPage.DataContext is HistoryViewModel history)
            history.SetFilter(GlobalSearchBox.Text);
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
