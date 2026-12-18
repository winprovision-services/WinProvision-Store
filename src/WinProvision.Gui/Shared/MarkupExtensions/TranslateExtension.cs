// Porte adaptado de UniGetUI.Avalonia.MarkupExtensions.TranslateExtension — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32a).
// Tradução pelo motor de idiomas (WinProvision.Platform.Localization): Languages/<locale>/**.json.
using Avalonia.Markup.Xaml;
using Avalonia.Metadata;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Shared.MarkupExtensions;

/// <summary>Uso: <c>Text="{t:Translate Some text}"</c>. Devolve a tradução do idioma atual, ou a própria chave.</summary>
public class TranslateExtension : MarkupExtension
{
    public TranslateExtension() { }

    public TranslateExtension(string text) => Text = text;

    [ConstructorArgument("text")]
    public string Text { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => Translate(Text);

    /// <summary>Traduz uma chave com o idioma atual; sem tradução, devolve a própria chave.</summary>
    public static string Translate(string key) => Localizer.T(key);
}
