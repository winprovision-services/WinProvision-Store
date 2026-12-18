// Montagem dos controles da página a partir da PageRecipe: o único lugar que cria botões e menus.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared;

public abstract partial class AbstractPackagesPage
{
    private const string ChevronIcon = "avares://WinProvision.Gui/Assets/Icons/Symbols/chevron_down_16_regular.svg";

    private readonly List<(RowMenuItem Recipe, MenuItem Control)> _rowMenuItems = [];
    private PackageRow? _rowMenuPackage;

    /// <summary>Cada página descreve aqui os próprios botões, menus e ações.</summary>
    protected abstract PageRecipe CreateRecipe();

    // ─── Apoio às receitas ────────────────────────────────────────────────────

    protected List<PackageRow> CheckedRows() =>
        ViewModel.FilteredPackages.GetCheckedPackages().Select(wrapper => wrapper.Package).ToList();

    protected List<PackageRow> Focused() => SelectedItem is { } package ? [package] : [];

    protected List<PackageRow> VisibleRows() => ViewModel.FilteredPackages.Select(wrapper => wrapper.Package).ToList();

    // ─── Botão principal ──────────────────────────────────────────────────────

    private void BuildMainButton(MainButtonRecipe recipe)
    {
        Toolbar.MainToolbarButtonIcon.Path = FluentIcon(recipe.Icon);
        Toolbar.MainToolbarButtonText.Text = recipe.Label;
        AutomationProperties.SetName(Toolbar.MainToolbarButton, recipe.Label);
        Toolbar.MainToolbarButton.Click += (_, _) => _ = recipe.Run();

        var hasMenu = recipe.Menu.Count > 0;
        Toolbar.MainToolbarButtonDropdown.IsVisible = hasMenu;
        // Sem a metade do dropdown, o botão principal arredonda também os cantos da direita
        Toolbar.MainToolbarButton.CornerRadius = hasMenu ? new CornerRadius(4, 0, 0, 4) : new CornerRadius(4);
        Toolbar.MainToolbarButton.Classes.Set("standalone", !hasMenu);

        if (hasMenu)
        {
            var flyout = new MenuFlyout();
            foreach (var entry in recipe.Menu)
            {
                if (entry.Run is not { } run)
                {
                    flyout.Items.Add(new Separator());
                    continue;
                }

                var item = new MenuItem { Header = entry.Label };
                item.Click += (_, _) => _ = run();
                flyout.Items.Add(item);
            }

            Toolbar.MainToolbarButtonDropdown.Flyout = flyout;
        }

        // O botão principal age sobre os pacotes marcados.
        EnableWhen(Toolbar.MainToolbarButton, () => HasCheckedPackages);
        EnableWhen(Toolbar.MainToolbarButtonDropdown, () => HasCheckedPackages);
    }

    // ─── Barra de ferramentas ─────────────────────────────────────────────────

    private void BuildToolbar(IReadOnlyList<ToolbarItem> items)
    {
        foreach (var item in items)
        {
            if (ReferenceEquals(item, ToolbarItem.Separator))
            {
                ViewModel.AddToolbarSeparator();
                continue;
            }

            Button? button = null;
            var openMenu = item.OpenMenu;
            button = ViewModel.AddToolbarButton(item.Icon, item.Label,
                openMenu is null ? item.Run ?? (() => { }) : () => openMenu(button!), item.ShowLabel);

            if (openMenu is not null)
            {
                if (button.Content is StackPanel content)
                    content.Children.Add(new SvgIcon { Path = ChevronIcon, Width = 12, Height = 12 });
                // No overflow o botão fica oculto: o menu se ancora no botão "mais".
                ViewModel.ToolbarEntries[^1] = ViewModel.ToolbarEntries[^1] with { InvokeAt = openMenu };
            }

            if (item.CanExecute is { } canExecute)
                EnableWhen(button, canExecute);
        }
    }

    // ─── Menu de contexto ─────────────────────────────────────────────────────

    private ContextMenu? BuildRowMenu(IReadOnlyList<RowMenuItem> items)
    {
        if (items.Count == 0)
            return null;

        var menu = new ContextMenu();
        foreach (var item in items)
            menu.Items.Add(BuildRowMenuItem(item));
        return menu;
    }

    private Control BuildRowMenuItem(RowMenuItem recipe)
    {
        if (ReferenceEquals(recipe, RowMenuItem.Separator))
            return new Separator();

        var item = new MenuItem
        {
            Header = recipe.Shortcut is null ? recipe.Label : ShortcutHeader(recipe.Label, recipe.Shortcut),
            Icon = recipe.Icon is null ? null : LoadMenuIcon(recipe.Icon),
        };
        if (recipe.Run is { } run)
            item.Click += (_, _) => _ = run();
        foreach (var child in recipe.Children)
            item.Items.Add(BuildRowMenuItem(child));

        if (recipe.UnavailableReason is { } reason)
        {
            item.IsEnabled = false;
            ToolTip.SetTip(item, reason);
            ToolTip.SetShowOnDisabled(item, true);
        }

        _rowMenuItems.Add((recipe, item));
        return item;
    }

    private void RefreshRowMenu(PackageRow package)
    {
        _rowMenuPackage = package;
        foreach (var (recipe, item) in _rowMenuItems)
        {
            if (recipe.LabelFor is { } labelFor)
                item.Header = labelFor(package);
            if (recipe.IsEnabled is { } isEnabled)
                item.IsEnabled = isEnabled(package);
            if (recipe.IsEnabledAsync is { } isEnabledAsync)
            {
                item.IsEnabled = false;
                _ = EnableLaterAsync(item, package, isEnabledAsync);
            }
        }
    }

    private async Task EnableLaterAsync(MenuItem item, PackageRow package, Func<PackageRow, Task<bool>> isEnabled)
    {
        var enabled = await isEnabled(package);
        // O menu pode ter sido reaberto em outro pacote enquanto a consulta rodava.
        if (ReferenceEquals(_rowMenuPackage, package))
            item.IsEnabled = enabled;
    }

    // ─── Ações de linha ───────────────────────────────────────────────────────

    private void PerformMainPackageAction(PackageRow? package)
    {
        if (package is not null)
            _ = _recipe.RowAction(package);
    }

    private Task ShowDetailsForPackage(PackageRow? package) =>
        package is not null && _recipe.Details(package) is { } actions
            ? PackageDetailsDialog.ShowAsync(this, package, actions)
            : Task.CompletedTask;

    private Task ShowInstallationOptionsForPackage(PackageRow? package) =>
        package is null ? Task.CompletedTask : _recipe.Options(package);
}
