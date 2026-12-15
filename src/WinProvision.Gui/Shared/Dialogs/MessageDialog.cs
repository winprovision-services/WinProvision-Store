// Janela modal simples, montada em código (sem XAML), para confirmar uma ação ou mostrar um aviso (BLOCO-33).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace WinProvision.Gui.Shared.Dialogs;

public static class MessageDialog
{
    /// <summary>
    /// Sem <paramref name="confirmLabel"/> mostra só "OK" e devolve <c>false</c>. Com ele, devolve <c>true</c>
    /// quando o usuário confirma e <c>false</c> ao cancelar ou fechar a janela.
    /// </summary>
    public static async Task<bool> ShowAsync(Control anchor, string title, string message, string? confirmLabel = null)
    {
        ArgumentNullException.ThrowIfNull(anchor);

        var owner = TopLevel.GetTopLevel(anchor) as Window;
        var window = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var secondary = new Button { Content = confirmLabel is null ? "OK" : "Cancelar", MinWidth = 96 };
        secondary.Click += (_, _) => window.Close(false);
        buttons.Children.Add(secondary);

        if (confirmLabel is not null)
        {
            var confirm = new Button { Content = confirmLabel, MinWidth = 96 };
            confirm.Classes.Add("accent");
            confirm.Click += (_, _) => window.Close(true);
            buttons.Children.Add(confirm);
        }

        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 20,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                buttons,
            },
        };

        if (owner is null)
        {
            window.Show();
            return false;
        }

        return await window.ShowDialog<bool>(owner);
    }
}
