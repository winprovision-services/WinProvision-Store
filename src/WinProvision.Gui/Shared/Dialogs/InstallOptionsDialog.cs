// Diálogo de opções de instalação ou atualização (BLOCO-34). Montado em código; escrito para o WinProvision,
// com a mesma finalidade do InstallOptionsWindow do UniGetUI (inspirado, sem cópia de código).
// O conteúdo é o InstallOptionsControl, o mesmo usado dentro da janela de detalhes.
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
    public static async Task<InstallOptions?> ShowAsync(Control anchor, PackageRow package, string confirmLabel,
        InstallOptions? initial = null, ManualOperationKind kind = ManualOperationKind.Install)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(package);

        var owner = TopLevel.GetTopLevel(anchor) as Window;
        var window = new Window
        {
            Title = $"Opções: {package.Name}",
            Width = 720,
            Height = 760,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        };

        // Com opções iniciais (item de coleção), a escolha volta a quem chamou e não é salva por pacote.
        var model = new InstallOptionsViewModel(package, kind, initial);
        model.CloseRequested += (_, _) => window.Close(null);

        var cancel = new Button { Content = "Cancelar", MinWidth = 96 };
        cancel.Click += (_, _) => window.Close(null);
        var confirm = new Button { Content = confirmLabel, MinWidth = 96 };
        confirm.Classes.Add("accent");
        confirm.Click += async (_, _) =>
        {
            var chosen = initial is null ? model.Effective() : model.Snapshot();
            try
            {
                await model.SaveAsync();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await MessageDialog.ShowAsync(anchor, package.Name, "Não foi possível salvar as opções: " + ex.Message);
            }

            window.Close(chosen);
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);

        buttons.Margin = new Thickness(16, 8, 16, 16);
        DockPanel.SetDock(buttons, Dock.Bottom);
        window.Content = new DockPanel
        {
            Children =
            {
                buttons,
                new ScrollViewer { Content = new InstallOptionsControl { DataContext = model, Margin = new Thickness(12) } },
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
