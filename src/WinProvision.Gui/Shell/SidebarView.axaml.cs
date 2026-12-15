// Porte adaptado de UniGetUI.Avalonia.Views.SidebarView — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// BLOCO-32-FIX: as duas listas (principal e rodapé) compartilham a seleção por código, sem TwoWay,
// porque cada lista só contém parte dos itens. O menu "Mais" lista LAN e Logs.
using Avalonia.Controls;
using Avalonia.Interactivity;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Shell;

public partial class SidebarView : UserControl
{
    public SidebarView()
    {
        InitializeComponent();
    }

    private void NavListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e) => SelectFrom(NavListBox.SelectedItem);

    private void FooterListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e) => SelectFrom(FooterListBox.SelectedItem);

    private void MoreButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel)
            return;

        var flyout = new MenuFlyout();
        foreach (var item in viewModel.MoreNavItems)
        {
            var entry = new MenuItem
            {
                Header = item.Title,
                Icon = new SvgIcon { Path = item.IconPath, Width = 16, Height = 16 },
            };
            entry.Click += (_, _) => viewModel.SelectNav(item);
            flyout.Items.Add(entry);
        }

        flyout.ShowAt(MoreButton);
    }

    /// <summary>Uma lista só informa a seleção quando tem um item; a limpeza da outra lista (null) é ignorada.</summary>
    private void SelectFrom(object? selected)
    {
        if (DataContext is MainWindowViewModel viewModel && selected is NavItem item)
            viewModel.SelectNav(item);
    }
}
