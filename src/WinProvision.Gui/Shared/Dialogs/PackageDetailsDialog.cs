// Janela de detalhes de um pacote (BLOCO-34). Somente leitura; escrita para o WinProvision,
// com a mesma finalidade do PackageDetailsWindow do UniGetUI (inspirado, sem cópia de código).
// BLOCO-32-FIX: o conteúdo foi extraído para BuildContent, reutilizado pelo painel de detalhes da página Descobrir.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public static class PackageDetailsDialog
{
    public static Task ShowAsync(Control anchor, PackageRow package)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(package);

        var owner = TopLevel.GetTopLevel(anchor) as Window;
        var window = new Window
        {
            Title = package.Name,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        };

        var close = new Button { Content = "Fechar", MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => window.Close();

        var content = BuildContent(package);
        content.Children.Add(close);
        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children = { content },
        };

        if (owner is null)
        {
            window.Show();
            return Task.CompletedTask;
        }

        return window.ShowDialog(owner);
    }

    /// <summary>Campos e descrição do pacote, sem botões. Usado pela janela e pelo painel de detalhes.</summary>
    public static StackPanel BuildContent(PackageRow package)
    {
        ArgumentNullException.ThrowIfNull(package);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowSpacing = 8,
            ColumnSpacing = 16,
        };
        var rows = new (string Label, string Value)[]
        {
            ("Nome", package.Name),
            ("ID", package.Id),
            ("Versão instalada", Or(package.Version)),
            ("Nova versão", Or(package.NewVersion)),
            ("Editor", Or(package.Publisher)),
            ("Fonte", package.Source.Name),
            ("Provedor", package.Identity.ProviderId),
        };
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = rows[i].Label, FontWeight = FontWeight.SemiBold, Opacity = 0.8 };
            var value = new SelectableTextBlock { Text = rows[i].Value, TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(label, i);
            Grid.SetColumn(label, 0);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            grid.Children.Add(label);
            grid.Children.Add(value);
        }

        return new StackPanel
        {
            Spacing = 16,
            Children =
            {
                grid,
                new SelectableTextBlock
                {
                    Text = string.IsNullOrWhiteSpace(package.Description) ? "Sem descrição disponível." : package.Description,
                    TextWrapping = TextWrapping.Wrap,
                },
            },
        };
    }

    private static string Or(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
}
