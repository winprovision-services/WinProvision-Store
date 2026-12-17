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
        ["OK"] = "OK",
        ["Discover Packages"] = "Descobrir Pacotes",
        ["Search for packages"] = "Pesquisar pacotes",
        ["Search for packages to start"] = "Procure por pacotes para começar",
        ["Search options"] = "Opções de pesquisa",
        ["Search mode"] = "Modo de pesquisa",
        ["Sources"] = "Fontes",
        ["Source"] = "Fonte",
        ["Filters"] = "Filtros",
        ["Reload"] = "Recarregar",
        ["Order by"] = "Classificar por",
        ["Order by:"] = "Classificar por:",
        ["Ascending"] = "Crescente",
        ["Ascendant"] = "Crescente",
        ["Descending"] = "Decrescente",
        ["Descendant"] = "Decrescente",
        ["Open"] = "Aberto",
        ["Closed"] = "Fechado",
        ["Name"] = "Nome",
        ["Package Name"] = "Nome do pacote",
        ["Package ID"] = "ID do pacote",
        ["Package"] = "Pacote",
        ["Id"] = "ID",
        ["Version"] = "Versão",
        ["New version"] = "Nova versão",
        ["Installer host"] = "Host do instalador",
        ["Download size"] = "Tamanho do download",
        ["Release date"] = "Data de lançamento",
        ["Price"] = "Preço",
        ["Both"] = "Ambos",
        ["Exact match"] = "Correspondência exata",
        ["Show similar packages"] = "Mostrar pacotes semelhantes",
        ["Instant search"] = "Pesquisa instantânea",
        ["Case sensitive"] = "Diferenciar maiúsculas e minúsculas",
        ["Ignore special characters"] = "Ignorar caracteres especiais",
        ["Select all"] = "Selecionar tudo",
        ["Clear selection"] = "Limpar seleção",
        ["Expand"] = "Expandir",
        ["Loading"] = "Carregando",
        ["Close"] = "Fechar",
        ["More"] = "Mais",
        ["More options"] = "Mais opções",
        ["Details panel"] = "Painel de detalhes",
        ["Package details"] = "Detalhes do pacote",
        ["Select a package to see its details"] = "Selecione um pacote para ver seus detalhes",
        ["Package manager preferences"] = "Preferências dos gerenciadores de pacotes",
        ["Columns"] = "Colunas",
        ["View modes"] = "Modos de exibição",
        ["List"] = "Lista",
        ["Grid"] = "Grade",
        ["Icons"] = "Ícones",
        ["Fit columns to the window"] = "Ajustar colunas à janela",
        ["Show details panel"] = "Mostrar painel de detalhes",
        ["Hide details panel"] = "Ocultar painel de detalhes",
        ["Install selection"] = "Instalar seleção",
        ["Install options"] = "Opções de instalação",
        ["Manual install"] = "Instalação manual",
        ["Add selection to bundle"] = "Adicionar à coleção",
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
