using System.Text.Json;
using System.Text.RegularExpressions;
using WinProvision.Contracts.Icons;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.Icons;

/// <summary>
/// Catálogo semântico de ícones (BLOCO-28) carregado do <c>icon-manifest.json</c>. Valida cada entrada antes de expor
/// caminhos: chaves no padrão do <c>icons.schema.json</c>, caminhos relativos sem <c>..</c> e arquivo existente dentro
/// da raiz de ativos. Não conhece Avalonia, WinUI nem qualquer provedor.
/// </summary>
public sealed partial class IconCatalog : IIconCatalog
{
    public const string ManifestFileName = "icon-manifest.json";

    private static readonly HashSet<int> AllowedSizes = [16, 20, 24];
    private static readonly HashSet<string> AllowedColorRoles =
        ["primary", "secondary", "tertiary", "accent", "success", "warning", "critical", "onAccent"];
    private static readonly HashSet<string> AllowedCategories = ["INTERFACE", "MARCA"];

    private readonly Dictionary<string, IconDescriptor> _icons;
    private readonly Dictionary<string, string> _aliases;
    private readonly List<string> _keys;

    private IconCatalog(Dictionary<string, IconDescriptor> icons, Dictionary<string, string> aliases)
    {
        _icons = icons;
        _aliases = aliases;
        _keys = icons.Keys.Order(StringComparer.Ordinal).ToList();
    }

    public IReadOnlyList<string> Keys => _keys;

    public IconDescriptor? Resolve(string semanticKey)
    {
        if (string.IsNullOrEmpty(semanticKey))
            return null;

        if (_icons.TryGetValue(semanticKey, out var icon))
            return icon;

        return _aliases.TryGetValue(semanticKey, out var target) && _icons.TryGetValue(target, out icon) ? icon : null;
    }

    /// <summary>Carrega <c>icon-manifest.json</c> de <paramref name="assetsRoot"/>.</summary>
    public static OperationResult<IconCatalog> Load(string assetsRoot)
    {
        var manifestPath = Path.Combine(assetsRoot, ManifestFileName);
        if (!File.Exists(manifestPath))
            return OperationResults.Fail<IconCatalog>(OperationErrorCode.CatalogError, "Manifesto de ícones ausente; execute scripts/Sync-Icons.ps1 -Generate.");

        try
        {
            return Parse(File.ReadAllText(manifestPath), assetsRoot);
        }
        catch (IOException ex)
        {
            return OperationResults.Fail<IconCatalog>(OperationErrorCode.CatalogError, $"Falha ao ler o manifesto de ícones: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return OperationResults.Fail<IconCatalog>(OperationErrorCode.CatalogError, $"Acesso negado ao manifesto de ícones: {ex.Message}");
        }
    }

    /// <summary>Interpreta o JSON do manifesto validando todas as entradas contra a raiz <paramref name="assetsRoot"/>.</summary>
    public static OperationResult<IconCatalog> Parse(string json, string assetsRoot)
    {
        IconManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(json, IconJsonContext.Default.IconManifest);
        }
        catch (JsonException ex)
        {
            return Invalid($"Manifesto de ícones inválido: {ex.Message}");
        }

        if (manifest is null || manifest.SchemaVersion != 1)
            return Invalid("Versão de esquema do manifesto de ícones não suportada.");

        var root = Path.GetFullPath(assetsRoot) + Path.DirectorySeparatorChar;
        var icons = new Dictionary<string, IconDescriptor>(StringComparer.Ordinal);
        foreach (var entry in manifest.Icons)
        {
            if (!KeyPattern().IsMatch(entry.Key))
                return Invalid($"Chave semântica fora do padrão: '{entry.Key}'.");
            if (icons.ContainsKey(entry.Key))
                return Invalid($"Chave semântica duplicada: '{entry.Key}'.");
            if (!AllowedSizes.Contains(entry.Size))
                return Invalid($"Tamanho de ícone não permitido em '{entry.Key}': {entry.Size}.");
            if (!AllowedColorRoles.Contains(entry.ColorRole))
                return Invalid($"Papel de cor inválido em '{entry.Key}': {entry.ColorRole}.");
            if (!AllowedCategories.Contains(entry.Category))
                return Invalid($"Categoria inválida em '{entry.Key}': {entry.Category}.");

            var absolute = ResolveAssetPath(root, entry.Path, out var error);
            if (absolute is null)
                return Invalid($"Ícone '{entry.Key}': {error}");

            icons[entry.Key] = new IconDescriptor(entry.Key, absolute, entry.Style, entry.Size, entry.ColorRole, entry.Category);
        }

        // Aliases legados podem usar PascalCase (ex.: "Alert"); só precisam apontar para um ícone existente e não colidir com uma chave.
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (alias, target) in manifest.Aliases ?? [])
        {
            if (string.IsNullOrWhiteSpace(alias))
                return Invalid("Alias vazio no manifesto de ícones.");
            if (icons.ContainsKey(alias))
                return Invalid($"Alias '{alias}' colide com uma chave semântica.");
            if (!icons.ContainsKey(target))
                return Invalid($"Alias órfão: '{alias}' -> '{target}'.");

            aliases[alias] = target;
        }

        return OperationResults.Ok(new IconCatalog(icons, aliases));
    }

    private static string? ResolveAssetPath(string assetRoot, string relative, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Split('/', '\\').Contains(".."))
        {
            error = $"caminho inválido '{relative}'.";
            return null;
        }

        var absolute = Path.GetFullPath(Path.Combine(assetRoot, relative));
        if (!absolute.StartsWith(assetRoot, StringComparison.OrdinalIgnoreCase))
        {
            error = $"caminho fora da raiz de ativos '{relative}'.";
            return null;
        }

        if (!File.Exists(absolute))
        {
            error = $"arquivo ausente '{relative}'.";
            return null;
        }

        return absolute;
    }

    private static OperationResult<IconCatalog> Invalid(string message) =>
        OperationResults.Fail<IconCatalog>(OperationErrorCode.CatalogError, message);

    [GeneratedRegex("^[a-z][a-z0-9.-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
