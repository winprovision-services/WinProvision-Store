// Porte adaptado de UniGetUI.Avalonia.Views.DialogPages.ManageIgnoredUpdatesWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using WinProvision.Core.Storage;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Features.Updates;

internal static class ManageIgnoredUpdatesDialog
{
    private const string Title = "Atualizações ignoradas";

    /// <summary>Lista as regras, permite remover uma ou todas. Devolve <c>true</c> se algo mudou.</summary>
    public static async Task<bool> ShowAsync(Control anchor, IgnoredUpdatesStore store)
    {
        if (TopLevel.GetTopLevel(anchor) is not IModalHost host)
            return false;

        var changed = false;
        var list = new StackPanel { Spacing = 4 };
        var reset = new Button { Content = "Redefinir lista", HorizontalAlignment = HorizontalAlignment.Right };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };

        void Apply(Action change)
        {
            try
            {
                change();
                changed = true;
                error.IsVisible = false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                error.Text = $"Não foi possível salvar a lista: {e.Message}";
                error.IsVisible = true;
            }

            Fill();
        }

        void Fill()
        {
            list.Children.Clear();
            var entries = store.Entries;
            reset.IsEnabled = entries.Count > 0;
            if (entries.Count == 0)
                list.Children.Add(new TextBlock { Text = "Nenhuma atualização ignorada.", Opacity = 0.6 });

            foreach (var entry in entries)
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,2*,*,Auto"), ColumnSpacing = 12 };
                Add(row, 0, new TextBlock { Text = entry.Name, TextTrimming = TextTrimming.CharacterEllipsis });
                Add(row, 1, new TextBlock { Text = Describe(entry.Rule), TextWrapping = TextWrapping.Wrap });
                Add(row, 2, new TextBlock { Text = entry.Source, Opacity = 0.7 });
                var remove = new Button { Content = "Remover" };
                remove.Click += (_, _) => Apply(() => store.Remove(entry.Key));
                Add(row, 3, remove);
                list.Children.Add(row);
            }
        }

        reset.Click += (_, _) => Apply(store.Clear);
        Fill();

        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(reset, Dock.Bottom);
        DockPanel.SetDock(error, Dock.Bottom);
        root.Children.Add(reset);
        root.Children.Add(error);
        root.Children.Add(new ScrollViewer { Content = list });

        await host.ShowModalAsync(new ModalContent(root, Title, 800, 500));
        return changed;
    }

    private static string Describe(string rule) => rule switch
    {
        IgnoredUpdatesStore.AllVersions => "Todas as versões",
        ['<', .. var date] => $"Pausado até {date}",
        _ => $"Versão {rule}",
    };

    private static void Add(Grid grid, int column, Control control)
    {
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }
}
