// Porte adaptado de UniGetUI.Avalonia.Views.DialogPages.PackageDetailsWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public partial class PackageDetailsWindow : Window
{
    public PackageDetailsWindow(PackageRow package, PackageDetailsActions actions)
    {
        AvaloniaXamlLoader.Load(this);

        var view = new PackageDetailsView(package, actions);
        view.CloseRequested += (_, _) => Close();
        Content = view;
        Opened += (_, _) => view.FocusMainAction();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
    }
}
