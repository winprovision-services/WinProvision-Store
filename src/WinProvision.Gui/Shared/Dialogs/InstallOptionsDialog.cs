// Diálogo de opções de instalação ou atualização (BLOCO-34). Montado em código; escrito para o WinProvision,
// com a mesma finalidade do InstallOptionsWindow do UniGetUI (inspirado, sem cópia de código).
// BLOCO-34-DETAILS: o formulário agora é o InstallOptionsForm, o mesmo usado dentro da janela de detalhes.
using WinProvision.Contracts.Packages;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using WinProvision.Gui.Features.Manual;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public static class InstallOptionsDialog
{
    /// <summary>Devolve as opções escolhidas, ou <c>null</c> se o usuário cancelar.</summary>
    /// <param name="allowVersion">Mostra o campo de versão exata (instalação); falso para atualizações.</param>
    public static async Task<InstallOptions?> ShowAsync(Control anchor, PackageRow package, bool allowVersion, string confirmLabel,
        InstallOptions? initial = null, ManualOperationKind kind = ManualOperationKind.Install)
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

        var form = new InstallOptionsForm(allowVersion);
        // Com opções iniciais (item de coleção), a escolha volta a quem chamou e não é salva por pacote.
        form.Write(initial ?? InstallOptionsStore.Load(package));

        form.AddManualSection(window, package, kind);

        var cancel = new Button { Content = "Cancelar", MinWidth = 96 };
        cancel.Click += (_, _) => window.Close(null);
        var confirm = new Button { Content = confirmLabel, MinWidth = 96 };
        confirm.Classes.Add("accent");
        confirm.Click += (_, _) =>
        {
            var chosen = form.Read();
            if (initial is null)
                InstallOptionsStore.Save(package, chosen);
            window.Close(chosen);
        };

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
                form.Content,
                buttons,
            },
        };

        if (owner is null)
        {
            window.Show();
            return null;
        }

        return await window.ShowDialog<InstallOptions?>(owner);
    }
}
