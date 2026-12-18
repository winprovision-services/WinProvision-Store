using System.Text.Json;
using System.Text.RegularExpressions;
using WinProvision.Contracts.Icons;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.Icons;

/// <summary>
/// Mapa de ícones: cada função (ex.: <c>action.delete</c>) aponta para um SVG no <c>icon-manifest.json</c>, a única
/// fonte editada à mão. Trocar um ícone é substituir o SVG ou mudar o caminho no mapa. Não conhece Avalonia.
/// </summary>
public sealed partial class IconCatalog : IIconCatalog
{
    public const string ManifestFileName = "icon-manifest.json";

    private readonly Dictionary<string, IconDescriptor> _icons;
    private readonly List<string> _keys;

    private IconCatalog(Dictionary<string, IconDescriptor> icons)
    {
        _icons = icons;
        _keys = icons.Keys.Order(StringComparer.Ordinal).ToList();
    }

    public IReadOnlyList<string> Keys => _keys;

    public IconDescriptor? Resolve(string semanticKey) =>
        !string.IsNullOrEmpty(semanticKey) && _icons.TryGetValue(semanticKey, out var icon) ? icon : null;

    /// <summary>Chave → caminho relativo, sem tocar no disco (a interface lê o mapa de um recurso embutido).</summary>
    public static OperationResult<IReadOnlyDictionary<string, string>> ReadMap(string json)
    {
        IconManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(json, IconJsonContext.Default.IconManifest);
        }
        catch (JsonException ex)
        {
            return InvalidMap($"Mapa de ícones inválido: {ex.Message}");
        }

        if (manifest is null || manifest.SchemaVersion != 2)
            return InvalidMap("Versão do mapa de ícones não suportada.");

        foreach (var (key, path) in manifest.Icons)
        {
            if (!KeyPattern().IsMatch(key))
                return InvalidMap($"Chave fora do padrão: '{key}'.");
            if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Split('/', '\\').Contains(".."))
                return InvalidMap($"Ícone '{key}': caminho inválido '{path}'.");
        }

        return OperationResults.Ok<IReadOnlyDictionary<string, string>>(
            new Dictionary<string, string>(manifest.Icons, StringComparer.Ordinal));
    }

    /// <summary>Carrega o mapa de <paramref name="assetsRoot"/> e confere que todo arquivo apontado existe.</summary>
    public static OperationResult<IconCatalog> Load(string assetsRoot)
    {
        string json;
        try
        {
            json = File.ReadAllText(Path.Combine(assetsRoot, ManifestFileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Invalid($"Falha ao ler o mapa de ícones: {ex.Message}");
        }

        var map = ReadMap(json);
        if (!map.IsSuccess)
            return Invalid(map.Message ?? "Mapa de ícones inválido.");

        var icons = new Dictionary<string, IconDescriptor>(StringComparer.Ordinal);
        foreach (var (key, relative) in map.Value!)
        {
            var absolute = Path.GetFullPath(Path.Combine(assetsRoot, relative));
            if (!File.Exists(absolute))
                return Invalid($"Ícone '{key}': arquivo ausente '{relative}'.");

            icons[key] = new IconDescriptor(key, absolute);
        }

        return OperationResults.Ok(new IconCatalog(icons));
    }

    private static OperationResult<IconCatalog> Invalid(string message) =>
        OperationResults.Fail<IconCatalog>(OperationErrorCode.CatalogError, message);

    private static OperationResult<IReadOnlyDictionary<string, string>> InvalidMap(string message) =>
        OperationResults.Fail<IReadOnlyDictionary<string, string>>(OperationErrorCode.CatalogError, message);

    [GeneratedRegex("^[a-z][a-z0-9.-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
