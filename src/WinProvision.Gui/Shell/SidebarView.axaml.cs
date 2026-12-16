// Porte adaptado de UniGetUI.Avalonia.Views.SidebarView — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
// BLOCO-32-FIX: as duas listas (principal e rodapé) compartilham a seleção por código, sem TwoWay,
// porque cada lista só contém parte dos itens. O menu "Mais" lista LAN e Logs.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Shell;

public partial class SidebarView : UserControl
{
    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<SidebarView, bool>(nameof(ShowLabels));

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
    }

    private static void MarkNavItem(object? sender, ContainerPreparedEventArgs e) => e.Container.Classes.Add("nav-item");

    private void UpdateSelectionPill()
    {
        if (DataContext is not MainWindowViewModel viewModel)
            return;

        var list = viewModel.NavItems.Contains(viewModel.SelectedNav) ? NavListBox : FooterListBox;
        var item = list.ContainerFromItem(viewModel.SelectedNav);
        var origin = item?.TranslatePoint(default, SidebarLayout);
        SelectionPill.IsVisible = origin is not null;
        if (item is null || origin is not { } point)
            return;

        var top = point.Y + (item.Bounds.Height - SelectionPill.Height) / 2;
        Canvas.SetLeft(SelectionPill, point.X);
        if (Math.Abs(Canvas.GetTop(SelectionPill) - top) > 0.5 || double.IsNaN(Canvas.GetTop(SelectionPill)))
            Canvas.SetTop(SelectionPill, top);
    }

    private void NavListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e) => SelectFrom(NavListBox.SelectedItem);

    private void FooterListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e) => SelectFrom(FooterListBox.SelectedItem);

    private void MoreButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel)
            return;

        var flyout = new MenuFlyout();
        var extensions = viewModel.EnabledExtensionItems.ToList();
        var previousWasExtension = false;
        foreach (var item in viewModel.MoreNavItems)
        {
            var isExtension = extensions.Contains(item);
            if (previousWasExtension && !isExtension)
                flyout.Items.Add(new Separator());
            previousWasExtension = isExtension;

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

    /// <summary>Botão direito na barra, como no UniGetUI: marca quais extensões ativadas ficam fixadas nela.</summary>
    private void ShowPinMenu(object? sender, ContextRequestedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel)
            return;

        var flyout = new MenuFlyout();
        foreach (var item in viewModel.EnabledExtensionItems)
        {
            var entry = new MenuItem
            {
                Header = item.Title,
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = viewModel.IsPinned(item),
            };
            entry.Click += (_, _) => viewModel.SetPinned(item, !viewModel.IsPinned(item));
            flyout.Items.Add(entry);
        }

        if (flyout.Items.Count == 0)
            return;

        flyout.ShowAt(SidebarLayout, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>Uma lista só informa a seleção quando tem um item; a limpeza da outra lista (null) é ignorada.</summary>
    private void SelectFrom(object? selected)
    {
        if (DataContext is MainWindowViewModel viewModel && selected is NavItem item)
            viewModel.SelectNav(item);
    }
}
