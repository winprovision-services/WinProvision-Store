// Layout padrão dos diálogos, portado dos ImmersiveDialog, ImmersiveConfirmationDialog e InstallOptionsWindow do
// UniGetUI — Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI.
// Quem chama monta só o corpo e os botões; título, rodapé, foco e fechamento são sempre os mesmos.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Threading;

namespace WinProvision.Gui.Shared.Dialogs;

public static class ModalDialog
{
    public const double OptionsWidth = 680;
    public const double ConfirmationWidth = 548;

    /// <summary>
    /// Mostra o diálogo e devolve o valor passado a <c>close</c>, ou o padrão do tipo quando o usuário o dispensa
    /// (botão de fechar, Esc ou clique fora).
    /// </summary>
    public static async Task<TResult?> ShowAsync<TResult>(
        Control anchor, string title, Func<Action<TResult>, Control> build,
        double maxWidth = OptionsWidth, double maxHeight = 880, bool fitContent = true)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(build);
        if (Host(anchor) is not { } host)
            return default;

        TResult? result = default;
        ModalContent? modal = null;
        var view = build(value =>
        {
            result = value;
            modal?.Close();
        });
        modal = new ModalContent(view, title, maxWidth, maxHeight) { FitContent = fitContent };
        await host.ShowModalAsync(modal);
        return result;
    }

    /// <summary>Diálogo de opções: corpo rolável, ação secundária à esquerda e a que prossegue à direita.</summary>
    public static Control Options(Control body, Button left, Button? right)
    {
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        left.HorizontalAlignment = HorizontalAlignment.Left;
        buttons.Children.Add(left);
        if (right is not null)
        {
            Grid.SetColumn(right, 1);
            buttons.Children.Add(right);
        }

        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new StackPanel { Margin = new Thickness(16, 4, 16, 16), Spacing = 12, Children = { body, buttons } },
        };
    }

    /// <summary>Confirmação ou aviso: corpo e uma faixa de rodapé com os botões em colunas iguais.</summary>
    public static Control Confirmation(Control body, Button primary, Button? secondary)
    {
        var buttons = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            ColumnSpacing = 8,
            Margin = new Thickness(24),
            Children = { primary },
        };
        primary.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (secondary is null)
        {
            Grid.SetColumn(primary, 1);
        }
        else
        {
            secondary.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(secondary, 1);
            buttons.Children.Add(secondary);
        }

        var footer = new Border { Child = buttons, CornerRadius = new CornerRadius(0, 0, 8, 8) };
        footer.Bind(Border.BackgroundProperty, footer.GetResourceObservable("AppDialogDarkBackground"));
        DockPanel.SetDock(footer, Dock.Bottom);
        return new DockPanel
        {
            Children = { footer, new ScrollViewer { Content = new Border { Padding = new Thickness(24, 8, 24, 24), Child = body } } },
        };
    }

    public static Button Button(string text, Action click, bool accent = false)
    {
        var button = new Button
        {
            Content = text,
            MinHeight = 32,
            Padding = new Thickness(12, 5),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        if (accent)
            button.Classes.Add("accent");
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Leva o teclado para o diálogo, para o Enter não repetir o botão que ficou atrás dele.</summary>
    public static void FocusWhenShown(Control control) =>
        control.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => control.Focus(), DispatcherPriority.Background);

    private static IModalHost? Host(Control anchor) =>
        TopLevel.GetTopLevel(anchor) as IModalHost
        ?? (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as IModalHost;
}
