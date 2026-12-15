// Diálogo de detalhes do pacote (BLOCO-34 / BLOCO-34-DETAILS). Abre a PackageDetailsWindow, porte fiel do
// PackageDetailsWindow do UniGetUI (MIT). BuildContent continua servindo ao painel de detalhes lateral da página Descobrir.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

/// <summary>
/// Ações ligadas à janela de detalhes. Cada página informa o próprio rótulo da ação principal e como executá-la;
/// a janela não conhece provedores nem serviços.
/// </summary>
/// <param name="MainActionLabel">Texto do botão principal (ex.: "Instalar", "Atualizar", "Desinstalar").</param>
/// <param name="ShowInstallOptions">Mostra a seção de opções de instalação (falso para desinstalar e coleções).</param>
/// <param name="AllowVersion">Mostra o campo de versão exata dentro das opções.</param>
/// <param name="RunMainAction">Executa a ação principal com as opções escolhidas; nulo desativa o botão.</param>
/// <param name="LoadDetails">Consulta os metadados completos (<c>GetDetailsAsync</c>); nulo mostra um aviso.</param>
public sealed record PackageDetailsActions(
    string MainActionLabel,
    bool ShowInstallOptions,
    bool AllowVersion,
    Func<PackageInstallOptions, Task>? RunMainAction,
    Func<PackageIdentity, CancellationToken, Task<OperationResult<PackageDetails>>>? LoadDetails);

public static class PackageDetailsDialog
{
    /// <summary>Abre a janela de detalhes do pacote, modal à janela da página quando houver uma.</summary>
    public static Task ShowAsync(Control anchor, PackageRow package, PackageDetailsActions actions)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(actions);

        var owner = TopLevel.GetTopLevel(anchor) as Window;
        var window = new PackageDetailsWindow(package, actions);

        if (owner is null)
        {
            window.Show();
            return Task.CompletedTask;
        }

        return window.ShowDialog(owner);
    }

    /// <summary>Campos e descrição do pacote, sem botões. Usado pelo painel de detalhes lateral da página Descobrir.</summary>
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
