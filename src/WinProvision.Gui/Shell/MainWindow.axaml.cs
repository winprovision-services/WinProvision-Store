// Porte adaptado de UniGetUI.Avalonia.Views.MainWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// Mantém apenas o comportamento de janela do Windows (arrastar, minimizar, maximizar, fechar) e
// atualiza a barra de operações quando a janela é ativada. O restante do code-behind do UniGetUI
// depende de serviços do UniGetUI.Core e não é portado nesta etapa.
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
        SettingsView settingsPage)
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

        // Uma operação terminada em qualquer página atualiza a barra de operações imediatamente.
        discoverPage.OperationFinished += RefreshOperations;
        updatesPage.OperationFinished += RefreshOperations;
        installedPage.OperationFinished += RefreshOperations;
        bundlesPage.OperationFinished += RefreshOperations;
        Activated += (_, _) => RefreshOperations();
    }

    private void RefreshOperations() => (DataContext as MainWindowViewModel)?.RefreshOperations();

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
    private void GlobalSearchBox_TextChanged(object? sender, TextChangedEventArgs e) =>
        GlobalSearchClearButton.IsVisible = !string.IsNullOrEmpty(GlobalSearchBox.Text);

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
