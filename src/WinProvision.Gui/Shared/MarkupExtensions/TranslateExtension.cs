// Porte adaptado de UniGetUI.Avalonia.MarkupExtensions.TranslateExtension — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32a).
// Tradução estática em pt-BR: sem catálogo de idiomas nesta etapa; chaves sem tradução voltam como estão.
using Avalonia.Markup.Xaml;
using Avalonia.Metadata;

namespace WinProvision.Gui.Shared.MarkupExtensions;

/// <summary>Uso: <c>Text="{t:Translate Some text}"</c>. Devolve a tradução pt-BR da chave, ou a própria chave.</summary>
public class TranslateExtension : MarkupExtension
{
    private static readonly Dictionary<string, string> PtBr = new(StringComparer.Ordinal)
    {
        ["Search for packages"] = "Pesquisar pacotes",
        ["Discover Packages"] = "Descobrir pacotes",
        ["Name"] = "Nome",
        ["Version"] = "Versão",
        ["Source"] = "Fonte",
        ["Filters"] = "Filtros",
        ["OK"] = "OK",
    };

    public TranslateExtension() { }

    public TranslateExtension(string text) => Text = text;

    [ConstructorArgument("text")]
    public string Text { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => Translate(Text);

    /// <summary>Traduz uma chave; sem tradução, devolve a própria chave.</summary>
    public static string Translate(string key) =>
        PtBr.TryGetValue(key, out var value) ? value : key;
}
