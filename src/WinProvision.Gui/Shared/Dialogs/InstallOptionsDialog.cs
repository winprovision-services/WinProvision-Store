// Diálogo de opções de instalação ou atualização (BLOCO-34). Montado em código; escrito para o WinProvision,
// com a mesma finalidade do InstallOptionsWindow do UniGetUI (inspirado, sem cópia de código).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public static class InstallOptionsDialog
{
    /// <summary>Devolve as opções escolhidas, ou <c>null</c> se o usuário cancelar.</summary>
    /// <param name="allowVersion">Mostra o campo de versão exata (instalação); falso para atualizações.</param>
    public static async Task<PackageInstallOptions?> ShowAsync(Control anchor, PackageRow package, bool allowVersion, string confirmLabel)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(package);

        var owner = TopLevel.GetTopLevel(anchor) as Window;
        var window = new Window
        {
            Title = $"Opções: {package.Name}",
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        };

        var version = new TextBox { PlaceholderText = "Mais recente", MaxLength = 128 };
        var scope = new ComboBox
        {
            ItemsSource = new[] { "Padrão do provedor", "Usuário", "Máquina (todos os usuários)" },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var silent = new CheckBox { Content = "Instalação silenciosa (sem interface do instalador)", IsChecked = true };
        var force = new CheckBox { Content = "Forçar (repetir mesmo se já estiver na versão pedida)" };
        var arguments = new TextBox { PlaceholderText = "Argumentos adicionais (opcional)", MaxLength = 1024 };

        var form = new StackPanel { Spacing = 10 };
        if (allowVersion)
            form.Children.Add(Labeled("Versão exata", version));
        form.Children.Add(Labeled("Escopo", scope));
        form.Children.Add(silent);
        form.Children.Add(force);
        form.Children.Add(Labeled("Argumentos personalizados", arguments));

        var cancel = new Button { Content = "Cancelar", MinWidth = 96 };
        cancel.Click += (_, _) => window.Close(null);
        var confirm = new Button { Content = confirmLabel, MinWidth = 96 };
        confirm.Classes.Add("accent");
        confirm.Click += (_, _) => window.Close(new PackageInstallOptions(
            Version: allowVersion ? version.Text : null,
            Scope: scope.SelectedIndex switch
            {
                1 => PackageScope.User,
                2 => PackageScope.Machine,
                _ => PackageScope.Default,
            },
            Silent: silent.IsChecked == true,
            Force: force.IsChecked == true,
            CustomArguments: arguments.Text));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);

        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 20,
            Children =
            {
                new TextBlock { Text = $"{package.Name} ({package.Id})", FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                form,
                buttons,
            },
        };

        if (owner is null)
        {
            window.Show();
            return null;
        }

        return await window.ShowDialog<PackageInstallOptions?>(owner);
    }

    private static StackPanel Labeled(string label, Control control) => new()
    {
        Spacing = 4,
        Children =
        {
            new TextBlock { Text = label, FontSize = 12, Opacity = 0.8 },
            control,
        },
    };
}
