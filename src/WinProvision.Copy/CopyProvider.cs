using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WinProvision.Copy;

public readonly record struct CopyKey(string Value);
public enum CopyRole { Title, Subtitle, Action, MenuAction, Status, Hint, DialogMessage, TechnicalDetail }
public enum PluralForm { One, Other }

public readonly record struct CopyArgument
{
    private readonly object _value;
    public string Name { get; }

    private CopyArgument(string name, object value) => (Name, _value) = (name, value);
    public static CopyArgument Text(string name, string value) => new(name, value);
    public static CopyArgument Number(string name, decimal value) => new(name, value);
    public static CopyArgument Date(string name, DateTimeOffset value) => new(name, value);
    public static CopyArgument List(string name, IReadOnlyList<string> value) => new(name, value);

    internal string Format(CultureInfo culture) => _value switch
    {
        decimal number => number.ToString("0.##", culture),
        DateTimeOffset date => date.ToString("g", culture),
        IReadOnlyList<string> list => FormatList(list, culture),
        string text => text,
        _ => throw new InvalidOperationException("Invalid copy argument")
    };

    private static string FormatList(IReadOnlyList<string> values, CultureInfo culture)
    {
        if (values.Count < 2) return values.FirstOrDefault() ?? string.Empty;

        bool portuguese = culture.TwoLetterISOLanguageName == "pt";
        string conjunction = portuguese ? " e " : " and ";
        string comma = !portuguese && values.Count > 2 ? "," : string.Empty;
        return string.Join(", ", values.Take(values.Count - 1)) + comma + conjunction + values[^1];
    }
}

public interface ICopyProvider
{
    string Language { get; }
    event EventHandler? Changed;
    void SetLanguage(string language);
    string Get(CopyKey key, params CopyArgument[] arguments);
    string Plural(CopyKey key, decimal count, params CopyArgument[] arguments);
}

public sealed partial class CopyProvider : ICopyProvider
{
    public const string DefaultLanguage = "pt-BR";
    public const string English = "en-US";
    private static readonly IReadOnlyDictionary<string, string> Portuguese = Load(DefaultLanguage);
    private static readonly IReadOnlyDictionary<string, string> AmericanEnglish = Load(English);
    private const string LanguageEnvironmentVariable = "WINPROVISION_LANGUAGE";
    private volatile string _language = ResolveInitialLanguage(Environment.GetEnvironmentVariable(LanguageEnvironmentVariable));

    public string Language => _language;
    public event EventHandler? Changed;

    internal static string ResolveInitialLanguage(string? language) =>
        string.Equals(language, English, StringComparison.OrdinalIgnoreCase) ? English : DefaultLanguage;

    public void SetLanguage(string language)
    {
        string selected = string.Equals(language, English, StringComparison.OrdinalIgnoreCase) ? English : DefaultLanguage;
        if (_language == selected) return;
        _language = selected;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public static PluralForm GetPluralForm(string language, decimal count) =>
        language == DefaultLanguage ? count == 1 ? PluralForm.One : PluralForm.Other
            : count == 1 && decimal.GetBits(count)[3] == 0 ? PluralForm.One : PluralForm.Other;

    public string Get(CopyKey key, params CopyArgument[] arguments) =>
        Render(key.Value, null, arguments);

    public string Plural(CopyKey key, decimal count, params CopyArgument[] arguments) =>
        Render(key.Value, count, [CopyArgument.Number("count", count), .. arguments]);

    private string Render(string key, decimal? count, CopyArgument[] arguments)
    {
        string language = Language;
        if (language == English && AmericanEnglish.TryGetValue(Variant(language, key, count), out string? translated))
            return Format(translated, language, arguments);

        string fallbackKey = Variant(DefaultLanguage, key, count);
        if (!Portuguese.TryGetValue(fallbackKey, out string? fallback))
            throw new KeyNotFoundException(fallbackKey);

        return Format(fallback, DefaultLanguage, arguments);
    }

    private static string Variant(string language, string key, decimal? count) =>
        count is null ? key : key + (GetPluralForm(language, count.Value) == PluralForm.One ? ".one" : ".other");

    private static string Format(string text, string language, CopyArgument[] arguments)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var values = new Dictionary<string, CopyArgument>(StringComparer.Ordinal);
        foreach (CopyArgument argument in arguments)
        {
            if (!values.TryAdd(argument.Name, argument))
                throw new ArgumentException($"Copy argument '{argument.Name}' was supplied more than once.", nameof(arguments));
        }

        return Placeholder().Replace(text, match => values.TryGetValue(match.Groups[1].Value, out CopyArgument value)
            ? value.Format(culture)
            : throw new FormatException(match.Value));
    }

    private static Dictionary<string, string> Load(string language)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var assembly = typeof(CopyProvider).Assembly;
        foreach (string area in new[] { "common", "operations", "notifications", "errors", "history", "packages", "installed", "updates", "discover", "collections", "provisioning", "lan", "office", "account", "managers", "shell", "about", "settings" })
        {
            string resource = $"WinProvision.Copy.Locales.{language}.{area}.json";
            using Stream stream = assembly.GetManifestResourceStream(resource) ?? throw new InvalidDataException(resource);
            foreach ((string key, string text) in ParseCatalog(stream, resource))
                result.Add(key, text);
        }
        return result;
    }

    internal static IReadOnlyDictionary<string, string> ParseCatalog(Stream stream, string resource)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(stream); }
        catch (JsonException exception) { throw new InvalidDataException($"Invalid text catalog '{resource}'.", exception); }
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.EnumerateObject().Any())
                throw new InvalidDataException($"Text catalog '{resource}' must be a non-empty JSON object.");

            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonProperty item in document.RootElement.EnumerateObject())
            {
                if (item.Value.ValueKind != JsonValueKind.Object
                    || !item.Value.TryGetProperty("text", out JsonElement value)
                    || value.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException($"Text catalog '{resource}' has an invalid entry '{item.Name}'.");
                entries.Add(item.Name, value.GetString()!);
            }
            return entries;
        }
    }

    [GeneratedRegex(@"\{([a-zA-Z][a-zA-Z0-9]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
