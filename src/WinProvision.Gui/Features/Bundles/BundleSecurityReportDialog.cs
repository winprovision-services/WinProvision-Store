// Porte adaptado de UniGetUI.Avalonia.Views.DialogPages.BundleSecurityReportDialog — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-43).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Features.Bundles;

public static class BundleSecurityReportDialog
{
    private const string Icons = "avares://WinProvision.Gui/Assets/Icons/fluent/mcp/";

    /// <summary>Devolve verdadeiro quando a coleção deve ser importada.</summary>
    public static async Task<bool> ShowAsync(Control anchor, BundleSecurityReport report)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(report);

        var gated = report.HasHighRisk;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        header.Children.Add(new SvgIcon
        {
            Path = Icons + (gated ? "warning_20_regular.svg" : "info_20_regular.svg"),
            Width = 26,
            Height = 26,
            VerticalAlignment = VerticalAlignment.Top,
        });
        var titles = new StackPanel { Spacing = 6, MaxWidth = 440 };
        titles.Children.Add(Text(gated
            ? "Esta coleção altera como os pacotes são instalados"
            : "Alguns pacotes usam opções de instalação fora do padrão", 16, bold: true));
        titles.Children.Add(Text(gated
            ? "Revise os itens abaixo. Os pacotes só serão adicionados à coleção se você continuar."
            : "Nada perigoso foi encontrado. Os itens estão listados para você saber o que a coleção pediu."));
        header.Children.Add(titles);

        var findings = new StackPanel { Spacing = 14 };
        foreach (var package in report.Packages.OrderByDescending(p => p.HasHighRisk).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            var section = new StackPanel { Spacing = 4 };
            section.Children.Add(Text(package.Name, 14, bold: true));
            section.Children.Add(Text($"{package.Id}  ·  {package.Manager}", 12));
            foreach (var finding in package.Findings)
            {
                var line = $"{(finding.HighRisk ? "Alto risco" : "Informação")}: {finding.Label}"
                    + (finding.Removed ? " (removido)" : finding.KeptByPermission ? " (mantido por permissão)" : "")
                    + (finding.Value.Length == 0 ? "" : "\n" + finding.Value);
                section.Children.Add(new Border
                {
                    BorderThickness = new Thickness(1),
                    BorderBrush = Brushes.Gray,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8),
                    Child = Text(line, 12),
                });
            }

            findings.Children.Add(section);
        }

        var body = new StackPanel { Spacing = 14, Children = { header, findings } };
        var result = await ModalDialog.ShowAsync<bool?>(anchor, "Relatório de segurança da coleção", close =>
        {
            var accept = ModalDialog.Button(gated ? "Importar mesmo assim" : "OK", () => close(true), accent: true);
            var cancel = gated ? ModalDialog.Button("Cancelar", () => close(false)) : null;
            ModalDialog.FocusWhenShown(cancel ?? accept);
            return ModalDialog.Confirmation(body, accept, cancel);
        }, maxWidth: 600, maxHeight: 540);

        // Sem alerta grave, fechar o diálogo também importa, como no UniGetUI.
        return result ?? !gated;
    }

    private static TextBlock Text(string value, double size = 13, bool bold = false) => new()
    {
        Text = value,
        FontSize = size,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        TextWrapping = TextWrapping.Wrap,
    };
}
