// Porte simplificado de ManageShortcutsWindow do UniGetUI — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-119).
using WinProvision.Platform.Localization;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Features.Shortcuts;

/// <summary>Lista os atalhos já decididos (ou todos, na área de trabalho) e deixa marcar quais excluir.</summary>
public static class ManageShortcutsDialog
{
    public static async Task ShowAsync(
        Control anchor,
        ShortcutKind kind,
        ShortcutVerdictStore store,
        ISettingsStore settings,
        StartMenuFolderStore? folders = null,
        StartMenuRelocator? relocator = null)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(settings);
        var desktop = kind is ShortcutKind.Desktop;
        var loaded = (await settings.LoadAsync()).Value;
        var autoDelete = new CheckBox
        {
            Content = Localizer.T("Automatically delete new desktop shortcuts, without asking"),
            IsChecked = loaded?.RemoveAllDesktopShortcuts == true,
            IsVisible = desktop,
        };
        var showAll = new CheckBox { Content = Localizer.T("Show all Start menu shortcuts"), IsVisible = !desktop };
        var rows = new StackPanel { Spacing = 6 };
        var empty = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = 0.7 };
        IReadOnlyList<ShortcutEntry> entries = [];

        void Reload()
        {
            entries = ShortcutManager.Build(kind, store, showAll.IsChecked == true);
            Render();
        }

        void Render()
        {
            rows.Children.Clear();
            var visible = entries.Where(entry => !entry.Forgotten).ToList();
            empty.IsVisible = visible.Count == 0;
            empty.Text = desktop
                ? Localizer.T("No desktop shortcut.")
                : Localizer.T("No Start menu shortcut has been handled yet. They appear here after an installation creates them.");
            foreach (var entry in visible)
                rows.Children.Add(Row(entry, () => Render()));
        }

        showAll.IsCheckedChanged += (_, _) => Reload();
        Reload();

        // Pastas por pacote (só Menu Iniciar): edição em memória, gravada junto com "Salvar".
        var rules = folders is null || desktop
            ? null
            : new Dictionary<string, string>(folders.Rules(), StringComparer.OrdinalIgnoreCase);
        var rulesPanel = new StackPanel { Spacing = 4 };
        void RenderRules()
        {
            rulesPanel.Children.Clear();
            if (rules is null)
                return;
            foreach (var key in rules.Keys.OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase).ToList())
            {
                var box = new TextBox { Text = rules[key], MinWidth = 180, Watermark = Localizer.T("Folder in Programs") };
                var captured = key;
                box.TextChanged += (_, _) => rules[captured] = box.Text ?? "";
                var remove = new Button { Content = "Remover", Padding = new Thickness(8, 2) };
                remove.Click += (_, _) =>
                {
                    rules.Remove(captured);
                    RenderRules();
                };
                var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
                line.Children.Add(new TextBlock { Text = key, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis });
                Grid.SetColumn(box, 1);
                Grid.SetColumn(remove, 2);
                line.Children.Add(box);
                line.Children.Add(remove);
                rulesPanel.Children.Add(line);
            }
        }

        var newPackage = new TextBox { Watermark = string.Format(Localizer.T("provider{0}package id (e.g.: winget{0}Mozilla.Firefox)"), "\\"), MinWidth = 240 };
        var newFolder = new TextBox { Watermark = "Pasta (ex.: Navegadores)", MinWidth = 140 };
        var add = new Button { Content = Localizer.T("Add rule"), Padding = new Thickness(8, 2) };
        add.Click += (_, _) =>
        {
            if (rules is null || string.IsNullOrWhiteSpace(newPackage.Text) || string.IsNullOrWhiteSpace(newFolder.Text))
                return;
            rules[newPackage.Text.Trim()] = newFolder.Text.Trim();
            newPackage.Text = newFolder.Text = "";
            RenderRules();
        };
        RenderRules();

        var saved = await ModalDialog.ShowAsync<bool>(anchor, desktop ? Localizer.T("Manage desktop shortcuts") : Localizer.T("Manage Start menu shortcuts"), close =>
        {
            var body = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        Text = Localizer.T("Checked shortcuts are deleted now and whenever an installation or update creates them again. Unchecked ones are kept."),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        Opacity = 0.7,
                    },
                    autoDelete,
                    showAll,
                    empty,
                    new ScrollViewer { MaxHeight = 360, Content = rows },
                },
            };
            if (rules is not null)
            {
                body.Children.Add(new TextBlock
                {
                    Text = Localizer.T("Folder per package: the shortcuts this package's installation creates go to that Start menu subfolder (and are removed together on uninstall)."),
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    Opacity = 0.7,
                    Margin = new Thickness(0, 8, 0, 0),
                });
                body.Children.Add(rulesPanel);
                body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { newPackage, newFolder, add } });
            }

            var reset = ModalDialog.Button(Localizer.T("Reset list"), () =>
            {
                foreach (var entry in entries)
                    entry.Forgotten = true;
                Render();
            });
            var save = ModalDialog.Button("Salvar", () => close(true), accent: true);
            var cancel = ModalDialog.Button("Cancelar", () => close(false));
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, save } };
            var left = new StackPanel { Orientation = Orientation.Horizontal, Children = { reset } };
            var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 8, 0, 0), Children = { left, actions } };
            Grid.SetColumn(actions, 1);
            body.Children.Add(footer);
            return new ScrollViewer { Content = new Border { Padding = new Thickness(16, 4, 16, 16), Child = body } };
        }, ModalDialog.OptionsWidth);

        // Só "Salvar" devolve true; fechar de outro modo descarta as alterações.
        if (!saved)
            return;

        var failed = ShortcutManager.Apply(store, entries);
        if (rules is not null && folders is not null && relocator is not null)
            ApplyRules(folders, relocator, rules);
        if (desktop && (await settings.LoadAsync()).Value is { } current && current.RemoveAllDesktopShortcuts != (autoDelete.IsChecked == true))
            await settings.SaveAsync(current with { RemoveAllDesktopShortcuts = autoDelete.IsChecked == true });

        if (failed.Count > 0)
            await MessageDialog.ShowAsync(anchor, Localizer.T("Manage shortcuts"), Localizer.T("Could not delete:") + "\n" + string.Join("\n", failed));
    }

    /// <summary>Grava as regras editadas e move, para a pasta nova, os atalhos soltos que parecem do pacote.</summary>
    public static void ApplyRules(StartMenuFolderStore folders, StartMenuRelocator relocator, IReadOnlyDictionary<string, string> edited)
    {
        foreach (var key in folders.Rules().Keys.Where(key => !edited.ContainsKey(key)))
            folders.SetRule(key, "");

        foreach (var (key, folder) in edited)
        {
            if (relocator.ResolveTargetDirectory(folder) is null)
            {
                // Pasta inválida (absoluta, com "..") não vira regra.
                folders.SetRule(key, "");
                continue;
            }

            folders.SetRule(key, folder);
            var split = key.IndexOf('\\');
            relocator.ApplyRule(key, relocator.FindRelocatable(key, split >= 0 ? key[(split + 1)..] : key));
        }
    }

    private static Control Row(ShortcutEntry entry, Action changed)
    {
        var delete = new CheckBox { Content = entry.Name, IsChecked = entry.IsDeletable };
        delete.IsCheckedChanged += (_, _) => entry.IsDeletable = delete.IsChecked == true;
        var open = new Button { Content = Localizer.T("Open location"), Padding = new Thickness(8, 2) };
        open.Click += (_, _) => Reveal(entry.Path);
        var forget = new Button { Content = "Esquecer", Padding = new Thickness(8, 2) };
        forget.Click += (_, _) =>
        {
            entry.Forgotten = true;
            changed();
        };
        open.IsEnabled = entry.ExistsOnDisk;
        var info = new StackPanel
        {
            Children =
            {
                delete,
                new TextBlock { Text = entry.Path, FontSize = 11, Opacity = 0.6, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, Margin = new Thickness(28, 0, 0, 0) },
            },
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { open, forget } };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { info, buttons } };
        Grid.SetColumn(buttons, 1);
        return grid;
    }

    private static void Reveal(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Sem o Explorer não há o que mostrar; a lista segue utilizável.
        }
    }
}
