// Porte de UniGetUI.Avalonia.Views.DialogPages.AboutWindow e Pages.AboutPages (About, ThirdPartyLicenses)
// — Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI.
// Como no original: janela com abas "Sobre" e Localizer.T("Third-party licenses"); aviso de isenção, versão e links úteis.
// Colaboradores e tradutores não se aplicam (sem traduções comunitárias nesta etapa).
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinProvision.Core.Diagnostics;
using WinProvision.Platform.Localization;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Features.More;

public static class AboutDialog
{
    private const string Repository = "https://github.com/winprovision-services/WinProvision-Store";

    private static readonly (string Name, string License, string Url)[] Components =
    [
        ("UniGetUI", "MIT — Martí Climent / Devolutions", "https://github.com/Devolutions/UniGetUI"),
        ("Windows Package Manager (winget-cli)", "MIT — Microsoft", "https://github.com/microsoft/winget-cli"),
        ("pinget", "MIT — Devolutions", "https://github.com/Devolutions/pinget"),
        ("Microsoft Fluent UI System Icons", "MIT — Microsoft", "https://github.com/microsoft/fluentui-system-icons"),
        ("Avalonia", "MIT — AvaloniaUI", "https://github.com/AvaloniaUI/Avalonia"),
        ("LocalSend (protocolo v2)", "Apache-2.0 — LocalSend", "https://github.com/localsend/protocol"),
        ("gsudo", "MIT — Gerardo Grignoli", "https://github.com/gerardog/gsudo"),
        ("aria2", "GPL-2.0-or-later — aria2", "https://github.com/aria2/aria2"),
        ("7-Zip Extra (7zr)", "LGPL-2.1+ / BSD — Igor Pavlov", "https://www.7-zip.org/"),
    ];

    public static Task ShowAsync(Control anchor) =>
        ModalDialog.ShowAsync<bool>(anchor, "Sobre o WinProvision Store", close =>
        {
            var tabs = new TabControl
            {
                Margin = new Thickness(8, 0, 8, 8),
                Items =
                {
                    new TabItem { Header = Localizer.T("About"), Content = AboutTab() },
                    new TabItem { Header = Localizer.T("Third-party licenses"), Content = LicensesTab() },
                },
            };
            var closeButton = ModalDialog.Button("Fechar", () => close(false));
            ModalDialog.FocusWhenShown(closeButton);
            return ModalDialog.Confirmation(tabs, closeButton, null);
        }, ModalDialog.OptionsWidth, 640);

    private static Control AboutTab()
    {
        var version = typeof(AboutDialog).Assembly.GetName().Version?.ToString(3);
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(16, 8) };
        panel.Children.Add(Heading("Sobre o WinProvision Store"));
        panel.Children.Add(new TextBlock
        {
            Text = "O WinProvision Store é um aplicativo que facilita o gerenciamento dos seus programas, reunindo em uma única interface gráfica os seus gerenciadores de pacotes de linha de comando.",
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(new SelectableTextBlock
        {
            Text = $"Você instalou o WinProvision Store versão {version}",
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 10),
        });
        panel.Children.Add(Disclaimer());
        var links = Heading("Links úteis");
        links.Margin = new Thickness(0, 10, 0, 4);
        panel.Children.Add(links);
        panel.Children.Add(Link("Página inicial do WinProvision Store", Repository));
        panel.Children.Add(Link("Relatar um problema ou sugerir um recurso", Repository + "/issues/new/choose"));
        panel.Children.Add(Link("Repositório do WinProvision Store", Repository));
        return Scroll(panel);
    }

    private static Control LicensesTab()
    {
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(16, 8) };
        panel.Children.Add(Heading("Licença do WinProvision Store"));
        panel.Children.Add(Body("Usar o WinProvision Store implica a aceitação da Licença MIT."));
        var third = Heading(Localizer.T("Third-party licenses"));
        third.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(third);
        panel.Children.Add(Body("O WinProvision Store não existiria sem os projetos de código aberto abaixo. Os avisos completos estão em THIRD-PARTY-NOTICES.md."));
        panel.Children.Add(new TextBlock
        {
            Text = $"{Components.Length} componentes",
            FontSize = 14,
            Opacity = 0.75,
            Margin = new Thickness(0, 0, 0, 8),
        });
        foreach (var (name, license, url) in Components)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), MinHeight = 32 };
            row.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            var licenseText = new TextBlock
            {
                Text = license,
                FontSize = 14,
                MaxWidth = 260,
                Margin = new Thickness(12, 0),
                Opacity = 0.75,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            ToolTip.SetTip(licenseText, license);
            Grid.SetColumn(licenseText, 1);
            var source = Link("Código-fonte", url);
            source.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(source, 2);
            row.Children.Add(licenseText);
            row.Children.Add(source);
            panel.Children.Add(row);
        }

        panel.Children.Add(Link("Abrir o arquivo completo de avisos", Repository + "/blob/main/THIRD-PARTY-NOTICES.md"));
        return Scroll(panel);
    }

    private static Border Disclaimer()
    {
        var icon = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 12, 0),
            Child = new TextBlock
            {
                Text = "!",
                FontWeight = FontWeight.Bold,
                FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        icon.Bind(Border.BackgroundProperty, icon.GetResourceObservable("WarningBannerIconBackground"));
        var text = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "Aviso", FontSize = 14, FontWeight = FontWeight.SemiBold },
                Body("O WinProvision Store é independente e não é afiliado a nenhum dos gerenciadores de pacotes compatíveis."),
            },
        };
        Grid.SetColumn(text, 1);
        var banner = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10),
            Margin = new Thickness(0, 6),
            Child = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { icon, text } },
        };
        banner.Classes.Add("warning-banner");
        return banner;
    }

    private static Button Link(string text, string url)
    {
        var label = new TextBlock { Text = text, FontSize = 14 };
        label.Classes.Add("hyperlink");
        AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
        var button = new Button
        {
            Content = label,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => Open(url);
        return button;
    }

    private static TextBlock Heading(string text) => new()
    {
        Text = text,
        FontFamily = new FontFamily("Segoe UI Variable Display"),
        FontSize = 24,
        FontWeight = FontWeight.Bold,
    };

    private static TextBlock Body(string text) => new() { Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap };

    private static ScrollViewer Scroll(Control content) => new()
    {
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        MaxHeight = 440,
        Content = content,
    };

    private static void Open(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            AppLog.Error(ex, "abrir-link");
        }
    }
}
