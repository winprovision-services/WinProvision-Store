// Formatos de bundle: winget export (schema 2.0, winget-cli, MIT — Copyright (c) Microsoft Corporation)
// e .ubundle do UniGetUI (MIT — Copyright (c) 2025 Martí Climent). Apenas o formato JSON é reproduzido;
// nenhum código-fonte foi copiado. Leitura/escrita via System.Text.Json sem reflexão (NativeAOT).
// Ver THIRD-PARTY-NOTICES.md.

using System.Text.Json;
using WinProvision.Contracts.Operations;

namespace WinProvision.Engine.Base.Bundles;

/// <summary>
/// Lê e escreve bundles nos formatos <c>winget export</c> e <c>.ubundle</c>. Não toca em disco nem executa processos.
/// </summary>
public static class PackageBundleCodec
{
    public const string WingetSchema = "https://aka.ms/winget-packages.schema.2.0.json";
    public const string WingetFormatVersion = "2.0";
    public const double UniGetUiExportVersion = 3;
    public const string UniGetUiIncompatibleInfo =
        "Pacotes incompatíveis não são instalados pelo WinProvision; listados apenas para registro.";

    private const string WingetPreIndexedType = "Microsoft.PreIndexed.Package";

    /// <summary>
    /// Escreve o bundle. Para <see cref="BundleFormat.Winget"/>, entradas de provedores que o winget não representa
    /// são omitidas.
    /// </summary>
    /// <returns>Quantidade de entradas omitidas (sempre 0 para <see cref="BundleFormat.UniGetUI"/>).</returns>
    public static int Write(Stream stream, PackageBundle bundle, BundleFormat format)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(bundle);

        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        return format switch
        {
            BundleFormat.Winget => WriteWinget(writer, bundle),
            BundleFormat.UniGetUI => WriteUniGetUi(writer, bundle),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Formato de bundle desconhecido.")
        };
    }

    /// <summary>Detecta o formato (winget ou .ubundle) e converte o JSON para <see cref="PackageBundle"/>.</summary>
    public static OperationResult<PackageBundle> Parse(ReadOnlyMemory<byte> utf8Json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8Json, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
        }
        catch (JsonException ex)
        {
            return OperationResults.Fail<PackageBundle>(OperationErrorCode.InvalidArgument, $"JSON inválido: {ex.Message}");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return OperationResults.Fail<PackageBundle>(OperationErrorCode.InvalidArgument, "O bundle deve ser um objeto JSON.");

            if (TryGetProperty(root, "Sources", out var sources) && sources.ValueKind == JsonValueKind.Array)
                return OperationResults.Ok(new PackageBundle(ParseWinget(sources)));

            if (TryGetProperty(root, "packages", out var packages) && packages.ValueKind == JsonValueKind.Array)
            {
                var incompatible = new List<IncompatibleBundleEntry>();
                var entries = ParseUniGetUi(packages, incompatible);
                if (TryGetProperty(root, "incompatible_packages", out var listed) && listed.ValueKind == JsonValueKind.Array)
                {
                    incompatible.AddRange(listed.EnumerateArray()
                        .Where(item => item.ValueKind == JsonValueKind.Object && !string.IsNullOrWhiteSpace(ReadString(item, "Id")))
                        .Select(ToIncompatible));
                }

                return OperationResults.Ok(new PackageBundle(entries) { Incompatible = incompatible });
            }

            return OperationResults.Fail<PackageBundle>(
                OperationErrorCode.InvalidArgument,
                "Formato de bundle não reconhecido (esperado winget export ou .ubundle).");
        }
    }

    /// <summary>Mapeia um nome de provedor/fonte para o identificador canônico, ou <c>null</c> se desconhecido.</summary>
    public static string? NormalizeProvider(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        return raw.Trim().ToLowerInvariant() switch
        {
            "winget" or "windows package manager" => "winget",
            "chocolatey" or "choco" => "chocolatey",
            "msstore" or "microsoft store" or "store" => "msstore",
            "winps" or "powershell" => "winps",
            "pwsh" or "powershell7" => "pwsh",
            _ => null
        };
    }

    private static int WriteWinget(Utf8JsonWriter writer, PackageBundle bundle)
    {
        var groups = new SortedDictionary<string, List<BundleEntry>>(StringComparer.Ordinal);
        var omitted = 0;

        foreach (var entry in bundle.Entries)
        {
            var source = WingetSourceName(entry.ProviderId);
            if (source is null)
            {
                omitted++;
                continue;
            }

            if (!groups.TryGetValue(source, out var list))
                groups[source] = list = [];
            list.Add(entry);
        }

        writer.WriteStartObject();
        writer.WriteString("$schema", WingetSchema);
        writer.WriteString("Version", WingetFormatVersion);
        writer.WriteStartArray("Sources");

        foreach (var (source, entries) in groups)
        {
            writer.WriteStartObject();
            writer.WriteStartArray("Packages");
            foreach (var entry in entries)
            {
                writer.WriteStartObject();
                writer.WriteString("PackageIdentifier", entry.PackageId);
                if (!string.IsNullOrWhiteSpace(entry.Version))
                    writer.WriteString("Version", entry.Version);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartObject("SourceDetails");
            writer.WriteString("Name", source);
            writer.WriteString("Type", WingetPreIndexedType);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        return omitted;
    }

    private static int WriteUniGetUi(Utf8JsonWriter writer, PackageBundle bundle)
    {
        writer.WriteStartObject();
        writer.WriteNumber("export_version", UniGetUiExportVersion);

        writer.WriteStartArray("packages");
        foreach (var entry in bundle.Entries)
        {
            // Como no UniGetUI, a Microsoft Store é uma fonte do WinGet, não um gerenciador separado.
            var store = entry.ProviderId == "msstore";
            var manager = ManagerDisplayName(store ? "winget" : entry.ProviderId);
            writer.WriteStartObject();
            writer.WriteString("Id", entry.PackageId);
            writer.WriteString("Name", string.IsNullOrWhiteSpace(entry.Name) ? entry.PackageId : entry.Name);
            writer.WriteString("Version", entry.Version ?? string.Empty);
            writer.WriteString("Source", store ? "msstore" : string.IsNullOrWhiteSpace(entry.Source) ? manager : entry.Source);
            writer.WriteString("ManagerName", manager);
            WriteRawObject(writer, "InstallationOptions", entry.InstallationOptions);
            WriteRawObject(writer, "Updates", entry.Updates);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteString("incompatible_packages_info", UniGetUiIncompatibleInfo);
        writer.WriteStartArray("incompatible_packages");
        foreach (var item in bundle.Incompatible)
        {
            writer.WriteStartObject();
            writer.WriteString("Id", item.PackageId);
            writer.WriteString("Name", item.Name);
            writer.WriteString("Version", item.Version);
            writer.WriteString("Source", item.Source);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
        return 0;
    }

    private static List<BundleEntry> ParseWinget(JsonElement sources)
    {
        var entries = new List<BundleEntry>();
        foreach (var source in sources.EnumerateArray())
        {
            if (source.ValueKind != JsonValueKind.Object)
                continue;

            var sourceName = TryGetProperty(source, "SourceDetails", out var details)
                ? ReadString(details, "Name")
                : null;
            var providerId = NormalizeProvider(sourceName) ?? sourceName?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(providerId))
                continue;

            if (!TryGetProperty(source, "Packages", out var packages) || packages.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var package in packages.EnumerateArray())
            {
                var packageId = ReadString(package, "PackageIdentifier");
                if (string.IsNullOrWhiteSpace(packageId))
                    continue;

                entries.Add(new BundleEntry(
                    providerId,
                    packageId.Trim(),
                    Version: ReadString(package, "Version"),
                    Source: sourceName));
            }
        }

        return entries;
    }

    private static void WriteRawObject(Utf8JsonWriter writer, string name, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return;

        writer.WritePropertyName(name);
        writer.WriteRawValue(json);
    }

    private static string? ReadObject(JsonElement obj, string name) =>
        TryGetProperty(obj, name, out var value) && value.ValueKind == JsonValueKind.Object ? value.GetRawText() : null;

    private static IncompatibleBundleEntry ToIncompatible(JsonElement item)
    {
        var id = ReadString(item, "Id")!.Trim();
        return new IncompatibleBundleEntry(id, ReadString(item, "Name") ?? id,
            ReadString(item, "Version") ?? string.Empty, ReadString(item, "Source") ?? string.Empty);
    }

    private static List<BundleEntry> ParseUniGetUi(JsonElement packages, List<IncompatibleBundleEntry> incompatible)
    {
        var entries = new List<BundleEntry>();
        foreach (var package in packages.EnumerateArray())
        {
            if (package.ValueKind != JsonValueKind.Object)
                continue;

            var packageId = ReadString(package, "Id");
            if (string.IsNullOrWhiteSpace(packageId))
                continue;

            var manager = ReadString(package, "ManagerName");
            var source = ReadString(package, "Source");
            var providerId = NormalizeProvider(manager)
                             ?? NormalizeProvider(BeforeColon(source))
                             ?? NormalizeProvider(source);
            if (providerId is null)
            {
                // Gerenciador que o motor não tem: a entrada é mantida só para registro.
                incompatible.Add(ToIncompatible(package));
                continue;
            }

            // "Gerenciador: fonte" vira só a fonte; a fonte msstore do WinGet é o provedor Microsoft Store.
            var colon = source?.IndexOf(": ", StringComparison.Ordinal) ?? -1;
            if (colon >= 0)
                source = source![(colon + 2)..];
            if (providerId == "winget" && string.Equals(source, "msstore", StringComparison.OrdinalIgnoreCase))
                providerId = "msstore";

            entries.Add(new BundleEntry(
                providerId,
                packageId.Trim(),
                Name: ReadString(package, "Name"),
                Version: ReadString(package, "Version"),
                Source: source)
            {
                InstallationOptions = ReadObject(package, "InstallationOptions"),
                Updates = ReadObject(package, "Updates"),
            });
        }

        return entries;
    }

    private static string? WingetSourceName(string providerId) => providerId switch
    {
        "winget" => "winget",
        "msstore" => "msstore",
        _ => null
    };

    private static string ManagerDisplayName(string providerId) => providerId switch
    {
        "winget" => "WinGet",
        "chocolatey" => "Chocolatey",
        "msstore" => "Microsoft Store",
        "winps" => "PowerShell",
        "pwsh" => "PowerShell7",
        _ => providerId
    };

    private static string? BeforeColon(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return value;

        var index = value.IndexOf(':');
        return index > 0 ? value[..index] : value;
    }

    private static string? ReadString(JsonElement obj, string name) =>
        TryGetProperty(obj, name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryGetProperty(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in obj.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }
}
