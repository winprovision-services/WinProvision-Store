// Parte do parser de "store show" derivada de UniGetUI.PackageEngine.Managers.MicrosoftStore/MicrosoftStoreOutput.cs (ParseShow, ParseKeyValues).
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI/blob/main/LICENSE
using System.Text;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.Parsing;
using WinProvision.Providers.MicrosoftStore.Interop;

namespace WinProvision.Providers.MicrosoftStore.Catalog;

/// <summary>
/// Microsoft Store catalog specialist: <c>store search</c> and <c>store show</c>. Every product it learns
/// (its ProductId and package family name) is written to the shared <see cref="StoreIdentityMap"/>.
/// It depends only on its Interop layer and shared base layers. It never references Bootstrap, Inventory or Installer.
/// </summary>
public sealed class StoreCatalog
{
    public const int MaxSearchLimit = 1000;

    private readonly StoreClient _client;
    private readonly StoreIdentityMap _identities;

    public StoreCatalog(StoreClient client, StoreIdentityMap identities)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _identities = identities ?? throw new ArgumentNullException(nameof(identities));
    }

    /// <summary>Searches the Store catalog. A search with no matches is a successful, empty result.</summary>
    public async Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
        string query,
        int limit = 25,
        CancellationToken cancellationToken = default)
    {
        var term = query?.Trim() ?? string.Empty;
        if (!IsValidArgument(term))
            return Invalid<IReadOnlyList<PackageSearchResult>>("A consulta de busca é obrigatória e não pode começar com '-'.");
        if (limit is < 1 or > MaxSearchLimit)
            return Invalid<IReadOnlyList<PackageSearchResult>>($"O limite de resultados deve estar entre 1 e {MaxSearchLimit}.");

        var run = await _client.RunStoreAsync(["search", term], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(run.ErrorCode, run.Message ?? "Falha na busca da Microsoft Store.", run.NativeExitCode);

        var command = run.Value;
        if (command.ErrorLine is { } error)
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(OperationErrorCode.CatalogError, error);
        if (!command.Succeeded)
            return command.FailureFor<IReadOnlyList<PackageSearchResult>>("search");

        var results = StoreCatalogParser.ParseSearch(command.StandardOutput)
            .Take(limit)
            .Select(item => new PackageSearchResult(
                new PackageIdentity(StoreIdentity.ProviderId, item.ProductId),
                item.Name,
                string.Empty,
                item.Publisher is { Length: > 0 } publisher ? publisher : null,
                item.Categories is { Length: > 0 } categories ? categories : null))
            .ToArray();

        return OperationResults.Ok<IReadOnlyList<PackageSearchResult>>(results);
    }

    /// <summary>Full metadata for one product, looked up by its Store product ID. Learns the product's package family when the Store reports it.</summary>
    public async Task<OperationResult<PackageDetails>> ShowAsync(string productId, CancellationToken cancellationToken = default)
    {
        var id = productId?.Trim() ?? string.Empty;
        if (!IsValidArgument(id))
            return Invalid<PackageDetails>("O identificador do produto é obrigatório e não pode começar com '-'.");

        var run = await _client.RunStoreAsync(["show", id], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<PackageDetails>(run.ErrorCode, run.Message ?? "Falha ao consultar o produto.", run.NativeExitCode);

        var command = run.Value;
        if (StoreCatalogParser.IndicatesNotFound(command.StandardOutput))
            return OperationResults.Fail<PackageDetails>(OperationErrorCode.PackageNotFound, $"Produto '{id}' não encontrado na Microsoft Store.", command.ExitCode);
        if (command.ErrorLine is { } error)
            return OperationResults.Fail<PackageDetails>(OperationErrorCode.CatalogError, error);
        if (!command.Succeeded)
            return command.FailureFor<PackageDetails>("show");

        var details = StoreCatalogParser.ParseShow(command.StandardOutput);
        if (details is null)
            return OperationResults.Fail<PackageDetails>(OperationErrorCode.CatalogError, $"Não foi possível interpretar os detalhes de '{id}'.");

        var productIdResolved = StoreIdentity.IsProductId(details.ProductId) ? details.ProductId!.Trim().ToUpperInvariant() : id.ToUpperInvariant();
        if (details.Pfn is { } family)
            _identities.RememberFamily(family, productIdResolved);

        var storePage = StoreIdentity.IsProductId(productIdResolved)
            ? $"https://apps.microsoft.com/detail/{Uri.EscapeDataString(productIdResolved)}"
            : null;

        return OperationResults.Ok(new PackageDetails(
            new PackageIdentity(StoreIdentity.ProviderId, productIdResolved),
            details.Name ?? id,
            string.Empty,
            details.Publisher ?? details.Developer,
            details.Description,
            storePage)
        {
            Author = details.Developer ?? details.Publisher,
            ManifestUrl = storePage,
            InstallerType = FormatInstallerType(details.Price),
            Tags = details.Categories ?? [],
        });
    }

    private static string FormatInstallerType(string? price) =>
        string.IsNullOrWhiteSpace(price) || price.Trim().Equals("Free", StringComparison.OrdinalIgnoreCase)
            ? "Microsoft Store"
            : $"Microsoft Store ({price.Trim()})";

    private static bool IsValidArgument(string value) =>
        !string.IsNullOrWhiteSpace(value) && !value.StartsWith('-');

    private static OperationResult<T> Invalid<T>(string message) =>
        OperationResults.Fail<T>(OperationErrorCode.InvalidArgument, message);
}

/// <summary>A product row from <c>store search</c>.</summary>
public sealed record StoreSearchItem(string Name, string ProductId, string? Publisher, string? Categories);

/// <summary>Fields of a product from <c>store show</c> that the provider uses.</summary>
public sealed record StoreProductDetails(
    string? Name,
    string? Publisher,
    string? Developer,
    string? Description,
    string? ProductId,
    string? Pfn,
    string? Price = null,
    IReadOnlyList<string>? Categories = null);

/// <summary>
/// Pure parsers for <c>store.exe</c> catalog output. No I/O, so every fixture is testable.
/// Tables are read by column header, so the Portuguese and English headers both work.
/// </summary>
public static class StoreCatalogParser
{
    private const char SectionMarker = '─'; // ─

    /// <summary>Product rows of a search table, de-duplicated by product ID. Rows without a name or product ID are skipped.</summary>
    public static IReadOnlyList<StoreSearchItem> ParseSearch(string output)
    {
        var table = BoxDrawingTableParser.Parse(
            output.Split('\n'),
            static headers =>
            {
                int[] anchors = BoxDrawingTableParser.FindAnchorColumns(headers, "price", "gamepass", "game pass");
                return anchors.Length > 0
                    ? anchors
                    : BoxDrawingTableParser.FindAnchorColumns(headers, "product id", "productid", "id");
            },
            static headers => BoxDrawingTableParser.FindAnchorColumns(headers, "product id", "productid", "id"));

        if (table is null)
            return [];

        int nameIndex = BoxDrawingTableParser.FindColumn(table.Headers, "name", "app", "title");
        int idIndex = BoxDrawingTableParser.FindColumn(table.Headers, "product id", "productid", "id");
        int publisherIndex = BoxDrawingTableParser.FindColumn(table.Headers, "publisher", "developer");
        int categoriesIndex = BoxDrawingTableParser.FindColumn(table.Headers, "categories", "category");
        if (nameIndex < 0 || idIndex < 0)
            return [];

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<StoreSearchItem>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            var name = BoxDrawingTableParser.Cell(row, nameIndex);
            var productId = BoxDrawingTableParser.Cell(row, idIndex);
            if (name.Length == 0 || productId.Length == 0 || !seen.Add(productId))
                continue;

            items.Add(new StoreSearchItem(
                name,
                productId,
                NullIfEmpty(BoxDrawingTableParser.Cell(row, publisherIndex)),
                NullIfEmpty(BoxDrawingTableParser.Cell(row, categoriesIndex))));
        }

        return items;
    }

    /// <summary>True when the Store reports that nothing matched the requested product.</summary>
    public static bool IndicatesNotFound(string output)
    {
        foreach (string line in output.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Contains("No product found", StringComparison.OrdinalIgnoreCase)
                || trimmed.Contains("No matches found", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>Reads the "Basic Information" and "Technical Information" fields of <c>store show</c>. Null when neither section exists.</summary>
    public static StoreProductDetails? ParseShow(string output)
    {
        var sections = ReadSections(output.Split('\n'));
        if (sections.Count == 0)
            return null;

        var basic = ParseKeyValues(sections.GetValueOrDefault("Basic Information"));
        var technical = ParseKeyValues(sections.GetValueOrDefault("Technical Information"));

        string? name = Field(basic, "Name");
        string? publisher = Field(basic, "Publisher");
        string? developer = Field(basic, "Developer");
        string? productId = Field(technical, "Product ID");
        string? pfn = Field(technical, "PFN");
        string? price = Field(basic, "Price");
        IReadOnlyList<string> categories = Field(basic, "Categories") is { } rawCategories
            ? rawCategories.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];
        string? description = ParseProse(sections.GetValueOrDefault("Description"));

        if (name is null && publisher is null && description is null && productId is null && pfn is null)
            return null;

        return new StoreProductDetails(name, publisher, developer, description, productId, pfn, price, categories);
    }

    private static Dictionary<string, List<string>> ReadSections(IEnumerable<string> rawLines)
    {
        var lines = rawLines.Select(line => BoxDrawingTableParser.StripAnsi(line).TrimEnd('\r')).ToList();
        var sections = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        string? current = null;

        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            string trimmed = line.Trim();
            if (i + 1 < lines.Count && trimmed.Length > 0 && !line.StartsWith(' ') && IsSectionUnderline(lines[i + 1]))
            {
                current = trimmed;
                sections.TryAdd(current, []);
                i++; // skip the underline
                continue;
            }

            if (current is not null)
                sections[current].Add(line);
        }

        return sections;
    }

    private static bool IsSectionUnderline(string line)
    {
        string trimmed = line.Trim();
        return trimmed.Length >= 3 && trimmed.All(c => c == SectionMarker);
    }

    private static Dictionary<string, string> ParseKeyValues(List<string>? lines)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (lines is null)
            return result;

        string? lastKey = null;
        foreach (string rawLine in lines)
        {
            string trimmed = rawLine.Trim();
            if (trimmed.Length == 0)
            {
                lastKey = null;
                continue;
            }

            int colon = trimmed.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                string key = trimmed[..colon].Trim();
                if (key.Length > 0)
                {
                    result[key] = trimmed[(colon + 1)..].Trim();
                    lastKey = key;
                    continue;
                }
            }

            if (lastKey is not null)
                result[lastKey] = result[lastKey].Length == 0 ? trimmed : $"{result[lastKey]} {trimmed}";
        }

        return result;
    }

    private static string? ParseProse(List<string>? lines)
    {
        if (lines is null || lines.Count == 0)
            return null;

        var paragraphs = new List<string>();
        var current = new StringBuilder();
        foreach (string rawLine in lines)
        {
            string trimmed = rawLine.Trim();
            if (trimmed.Length == 0)
            {
                Flush(paragraphs, current);
                continue;
            }

            if (current.Length > 0)
                current.Append(' ');
            current.Append(trimmed);
        }

        Flush(paragraphs, current);
        return paragraphs.Count > 0 ? string.Join("\n\n", paragraphs) : null;

        static void Flush(List<string> target, StringBuilder builder)
        {
            if (builder.Length == 0)
                return;

            target.Add(builder.ToString());
            builder.Clear();
        }
    }

    private static string? Field(Dictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var value) && value.Length > 0 ? value : null;

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
}
