// Porte adaptado de UniGetUI.Avalonia.Views.DialogPages.ManageAutoUpdatesWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using WinProvision.Platform.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Settings;

internal static class ManageAutoUpdatesDialog
{
    private static string Title => Localizer.T("Packages marked for automatic update");

    /// <summary>Lista os pacotes marcados e permite desmarcá-los.</summary>
    public static async Task ShowAsync(Control anchor)
    {
        if (TopLevel.GetTopLevel(anchor) is not IModalHost host)
            return;

        var list = new StackPanel { Spacing = 4 };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };

        void Fill()
        {
            list.Children.Clear();
            var marked = InstallOptionsStore.ListAutoUpdate();
            if (marked.Count == 0)
                list.Children.Add(new TextBlock { Text = Localizer.T("No package marked. Mark it in the package's installation options."), Opacity = 0.6, TextWrapping = TextWrapping.Wrap });

            foreach (var (providerId, packageId) in marked)
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 12 };
                Add(row, 0, new TextBlock { Text = packageId, TextTrimming = TextTrimming.CharacterEllipsis });
                Add(row, 1, new TextBlock { Text = providerId, Opacity = 0.7 });
                var remove = new Button { Content = Localizer.T("Remove") };
                remove.Click += (_, _) =>
                {
                    try
                    {
                        InstallOptionsStore.Unmark(providerId, packageId);
                        error.IsVisible = false;
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        error.Text = string.Format(Localizer.T("Could not save the list: {0}"), e.Message);
                        error.IsVisible = true;
                    }

                    Fill();
                };
                Add(row, 2, remove);
                list.Children.Add(row);
            }
        }

        Fill();
        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(error, Dock.Bottom);
        root.Children.Add(error);
        root.Children.Add(new ScrollViewer { Content = list });
        await host.ShowModalAsync(new ModalContent(root, Title, 700, 450));
    }

    private static void Add(Grid grid, int column, Control control)
    {
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }
}
