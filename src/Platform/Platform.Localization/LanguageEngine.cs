using System.Text.Json;

namespace WinProvision.Platform.Localization;

/// <summary>
/// Motor de idiomas no modelo do UniGetUI: a chave é o texto em inglês e o valor é a tradução.
/// Cada locale vive em <c>Languages/&lt;locale&gt;/</c>; todos os <c>.json</c> dessa pasta, em qualquer subpasta,
/// são somados. Sem tradução, a chave volta como está. Sem reflexão (compatível com NativeAOT).
/// </summary>
public sealed class LanguageEngine
{
    public const string FallbackLocale = "en";

    private readonly Dictionary<string, string> _strings;

    // Inglês, usado chave a chave quando o idioma escolhido não tem a tradução (fallback).
    private readonly Dictionary<string, string> _english;

    private LanguageEngine(string locale, Dictionary<string, string> strings, Dictionary<string, string> english)
    {
        Locale = locale;
        _strings = strings;
        _english = english;
    }

    /// <summary>Locale efetivamente carregado (pode diferir do pedido, por exemplo <c>pt</c> vira <c>pt-BR</c>).</summary>
    public string Locale { get; }

    /// <summary>Locales disponíveis em <paramref name="languagesRoot"/>, em ordem alfabética.</summary>
    public static IReadOnlyList<string> AvailableLocales(string languagesRoot)
    {
        if (!Directory.Exists(languagesRoot))
            return [];

        return Directory.GetDirectories(languagesRoot)
            .Select(dir => Path.GetFileName(dir))
            .Where(name => !string.IsNullOrEmpty(name))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Carrega o idioma pedido. Ordem de resolução: correspondência exata (sem diferenciar maiúsculas),
    /// depois a língua base (<c>pt</c> → primeiro <c>pt-*</c>), depois <c>en</c>.
    /// </summary>
    public static LanguageEngine Load(string languagesRoot, string requestedLocale)
    {
        string locale = Resolve(languagesRoot, requestedLocale);
        Dictionary<string, string> english = ReadLocale(Path.Combine(languagesRoot, FallbackLocale));
        Dictionary<string, string> strings = locale.Equals(FallbackLocale, StringComparison.OrdinalIgnoreCase)
            ? english
            : ReadLocale(Path.Combine(languagesRoot, locale));
        return new LanguageEngine(locale, strings, english);
    }

    /// <summary>Resolve o nome da pasta do locale, sem carregar nada.</summary>
    public static string Resolve(string languagesRoot, string requestedLocale)
    {
        string requested = (requestedLocale ?? string.Empty).Trim().Replace('_', '-');
        IReadOnlyList<string> available = AvailableLocales(languagesRoot);

        string? exact = available.FirstOrDefault(l => l.Equals(requested, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
            return exact;

        if (requested.Length > 0)
        {
            string prefix = requested.Split('-')[0];
            string? baseMatch = available.FirstOrDefault(l =>
                l.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase)
                || l.Equals(prefix, StringComparison.OrdinalIgnoreCase));
            if (baseMatch is not null)
                return baseMatch;
        }

        return available.FirstOrDefault(l => l.Equals(FallbackLocale, StringComparison.OrdinalIgnoreCase))
               ?? FallbackLocale;
    }

    /// <summary>Traduz uma chave; sem tradução, devolve a própria chave.</summary>
    public string Translate(string key)
    {
        if (string.IsNullOrEmpty(key))
            return "";

        if (_strings.TryGetValue(key, out string? value) && value.Length > 0)
            return value;

        // Sem tradução neste idioma: usa o inglês da mesma chave (nunca outro idioma).
        return _english.TryGetValue(key, out string? english) && english.Length > 0 ? english : key;
    }

    /// <summary>Traduz e substitui os marcadores <c>{0}</c>, <c>{1}</c>... pelos argumentos, sem <c>string.Format</c>.</summary>
    public string Translate(string key, params string[] args)
    {
        string text = Translate(key);
        for (int i = 0; i < args.Length; i++)
            text = text.Replace("{" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}", args[i], StringComparison.Ordinal);
        return text;
    }

    private static Dictionary<string, string> ReadLocale(string localeDirectory)
    {
        Dictionary<string, string> strings = new(StringComparer.Ordinal);
        if (!Directory.Exists(localeDirectory))
            return strings;

        // Ordem ordinal: o resultado é determinístico. Se a mesma chave aparecer em dois arquivos, vale o primeiro.
        IEnumerable<string> files = Directory
            .EnumerateFiles(localeDirectory, "*.json", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal);

        foreach (string file in files)
            ReadFile(file, strings);

        return strings;
    }

    private static void ReadFile(string file, Dictionary<string, string> strings)
    {
        using FileStream stream = File.OpenRead(file);
        using JsonDocument document = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });

        if (document.RootElement.ValueKind != JsonValueKind.Object)
            return;

        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String)
                continue;

            strings.TryAdd(property.Name, property.Value.GetString() ?? "");
        }
    }
}
