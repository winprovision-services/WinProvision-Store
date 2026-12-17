using System.Globalization;
using System.Text.RegularExpressions;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.Parsing;
using WinProvision.Providers.WinGet.Interop;

namespace WinProvision.Providers.WinGet.Catalog;

/// <summary>
/// WinGet catalog specialist: package search, details, version listing and source management.
/// Depends only on its Interop layer and shared base layers. It never references Installer or Inventory.
/// </summary>
public sealed class WinGetCatalog
{
    public const string ProviderId = "winget";
    public const int MaxSearchLimit = 1000;

    private readonly WinGetClient _client;

    public WinGetCatalog(WinGetClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>Searches the catalog. A search with no matches is a successful, empty result.</summary>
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

        var run = await _client.RunWinGetAsync(
            ["search", term, "--count", limit.ToString(CultureInfo.InvariantCulture), "--disable-interactivity"],
            null,
            cancellationToken).ConfigureAwait(false);

        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(run.ErrorCode, run.Message ?? "Falha na busca do WinGet.", run.NativeExitCode);

        var command = run.Value;
        if (command.IsNoResults)
            return OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([]);
        if (!command.Succeeded)
            return command.FailureFor<IReadOnlyList<PackageSearchResult>>("search");

        return OperationResults.Ok(WinGetCatalogParser.ParseSearch(command.StandardOutput));
    }

    /// <summary>Full metadata for one package (exact id match).</summary>
    public async Task<OperationResult<PackageDetails>> ShowAsync(string packageId, CancellationToken cancellationToken = default) =>
        await ShowAsync(packageId, null, cancellationToken).ConfigureAwait(false);

    /// <summary>Full metadata for one version of a package; a null <paramref name="version"/> shows the latest.</summary>
    public async Task<OperationResult<PackageDetails>> ShowAsync(string packageId, string? version, CancellationToken cancellationToken = default)
    {
        var id = packageId?.Trim() ?? string.Empty;
        if (!IsValidArgument(id))
            return Invalid<PackageDetails>("O identificador do pacote é obrigatório e não pode começar com '-'.");

        var wanted = version?.Trim();
        if (wanted is { Length: > 0 } && !IsValidArgument(wanted))
            return Invalid<PackageDetails>("A versão não pode começar com '-'.");

        List<string> arguments = ["show", "--id", id, "--exact"];
        if (wanted is { Length: > 0 })
            arguments.AddRange(["--version", wanted]);
        arguments.Add("--disable-interactivity");

        var run = await _client.RunWinGetAsync(
            arguments,
            null,
            cancellationToken).ConfigureAwait(false);

        if (run.Value is null)
            return OperationResults.Fail<PackageDetails>(run.ErrorCode, run.Message ?? "Falha ao consultar o pacote.", run.NativeExitCode);

        var command = run.Value;
        if (command.IsNotFound || command.IsNoResults)
            return OperationResults.Fail<PackageDetails>(OperationErrorCode.PackageNotFound, $"Pacote '{id}' não encontrado no WinGet.", command.ExitCode);
        if (!command.Succeeded)
            return command.FailureFor<PackageDetails>("show");

        var details = WinGetCatalogParser.ParseShow(command.StandardOutput, id);
        return details is null
            ? OperationResults.Fail<PackageDetails>(OperationErrorCode.CatalogError, $"Não foi possível interpretar os detalhes de '{id}'.")
            : OperationResults.Ok(details);
    }

    /// <summary>Every version the catalog offers for one package, newest first as WinGet prints them.</summary>
    public async Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(string packageId, CancellationToken cancellationToken = default)
    {
        var id = packageId?.Trim() ?? string.Empty;
        if (!IsValidArgument(id))
            return Invalid<IReadOnlyList<string>>("O identificador do pacote é obrigatório e não pode começar com '-'.");

        var run = await _client.RunWinGetAsync(
            ["show", "--id", id, "--exact", "--versions", "--disable-interactivity"],
            null,
            cancellationToken).ConfigureAwait(false);

        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<string>>(run.ErrorCode, run.Message ?? "Falha ao listar versões.", run.NativeExitCode);

        var command = run.Value;
        if (command.IsNotFound || command.IsNoResults)
            return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.PackageNotFound, $"Pacote '{id}' não encontrado no WinGet.", command.ExitCode);
        if (!command.Succeeded)
            return command.FailureFor<IReadOnlyList<string>>("show --versions");

        return OperationResults.Ok(WinGetCatalogParser.ParseVersions(command.StandardOutput));
    }

    /// <summary>Lists the package sources configured for the current user.</summary>
    public async Task<OperationResult<IReadOnlyList<PackageSource>>> ListSourcesAsync(CancellationToken cancellationToken = default)
    {
        var run = await _client.ListSourcesAsync(cancellationToken).ConfigureAwait(false);

        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageSource>>(run.ErrorCode, run.Message ?? "Falha ao listar fontes.", run.NativeExitCode);
        if (!run.Value.Succeeded)
            return run.Value.FailureFor<IReadOnlyList<PackageSource>>("source list");

        return OperationResults.Ok(WinGetCatalogParser.ParseSources(run.Value.StandardOutput));
    }

    /// <summary>Adds a package source. <paramref name="type"/> is passed to WinGet only when provided.</summary>
    public async Task<OperationResult> AddSourceAsync(
        string name,
        string url,
        string? type = null,
        CancellationToken cancellationToken = default)
    {
        var sourceName = name?.Trim() ?? string.Empty;
        var sourceUrl = url?.Trim() ?? string.Empty;
        if (!IsValidArgument(sourceName) || !IsValidArgument(sourceUrl))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "Nome e URL da fonte são obrigatórios e não podem começar com '-'.");

        List<string> arguments = ["source", "add", "--name", sourceName, "--arg", sourceUrl];
        if (!string.IsNullOrWhiteSpace(type))
            arguments.AddRange(["--type", type.Trim()]);
        arguments.AddRange(["--accept-source-agreements", "--disable-interactivity"]);

        return ToResult(await _client.RunWinGetAsync(arguments, null, cancellationToken).ConfigureAwait(false), "source add");
    }

    /// <summary>Removes a package source by name.</summary>
    public async Task<OperationResult> RemoveSourceAsync(string name, CancellationToken cancellationToken = default)
    {
        var sourceName = name?.Trim() ?? string.Empty;
        if (!IsValidArgument(sourceName))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O nome da fonte é obrigatório e não pode começar com '-'.");

        return ToResult(
            await _client.RunWinGetAsync(["source", "remove", "--name", sourceName, "--disable-interactivity"], null, cancellationToken).ConfigureAwait(false),
            "source remove");
    }

    /// <summary>Resets the package sources to WinGet's defaults.</summary>
    public async Task<OperationResult> ResetSourcesAsync(CancellationToken cancellationToken = default) =>
        ToResult(await _client.ResetSourcesAsync(cancellationToken).ConfigureAwait(false), "source reset");

    private static OperationResult ToResult(OperationResult<WinGetCommandResult> run, string operation)
    {
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? $"Falha em '{operation}'.", run.NativeExitCode);

        return run.Value.Succeeded ? OperationResult.Ok() : run.Value.Failure(operation);
    }

    private static bool IsValidArgument(string value) =>
        !string.IsNullOrWhiteSpace(value) && !value.StartsWith('-');

    private static OperationResult<T> Invalid<T>(string message) =>
        OperationResults.Fail<T>(OperationErrorCode.InvalidArgument, message);
}

/// <summary>
/// Pure parsers for WinGet catalog output. No I/O, so every fixture is testable.
/// Key names are matched in English and Brazilian Portuguese; the table parser is locale-independent.
/// </summary>
public static partial class WinGetCatalogParser
{
    /// <summary>Rótulos do "winget show" (inglês e pt-BR) → nome interno do campo.</summary>
    private static readonly Dictionary<string, string> ShowKeyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Version"] = "version", ["Versão"] = "version",
        ["Publisher"] = "publisher", ["Editor"] = "publisher", ["Fornecedor"] = "publisher",
        ["Author"] = "author", ["Autor"] = "author",
        ["Description"] = "description", ["Descrição"] = "description",
        ["Homepage"] = "homepage", ["Página inicial"] = "homepage",
        ["License"] = "license", ["Licença"] = "license",
        ["License Url"] = "licenseUrl", ["URL da licença"] = "licenseUrl",
        ["Release Notes"] = "notes", ["Notas de Versão"] = "notes",
        ["Release Notes Url"] = "notesUrl", ["URL de Notas de Versão"] = "notesUrl",
        ["Tags"] = "tags", ["Marcas"] = "tags",
        ["Installer Type"] = "installerType", ["Tipo de instalador"] = "installerType",
        ["Installer Url"] = "installerUrl", ["URL do instalador"] = "installerUrl",
        ["Installer SHA256"] = "installerSha256", ["Instalador SHA256"] = "installerSha256",
        ["Release Date"] = "releaseDate", ["Data do Lançamento"] = "releaseDate",
        ["Dependencies"] = "dependencies", ["Dependências"] = "dependencies",
    };

    public static IReadOnlyList<PackageSearchResult> ParseSearch(string output)
    {
        var table = PositionalTableParser.Parse(output);
        var results = new List<PackageSearchResult>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            if (row.Count < 3 || string.IsNullOrWhiteSpace(row[1]))
                continue; // footers such as "2 pacotes encontrados" have no id cell
            if (IsMetadataRow(row) || !IsPackageId(row[1]))
                continue; // detail lines such as "Command: git", "Moniker: code" or "Tag: git" are not packages

            // Version is followed by an optional Match column and then Source: take the first token of the version cell.
            var source = row.Count >= 4 ? row[^1] : null;
            if (source is not null && IsMetadataLabel(source))
                source = null;

            results.Add(new PackageSearchResult(
                new PackageIdentity(WinGetCatalog.ProviderId, row[1], string.IsNullOrWhiteSpace(source) ? null : source),
                row[0],
                FirstToken(row[2])));
        }

        return results;
    }

    /// <summary>True when a table row is really a "Label: value" detail line that WinGet prints under a result.</summary>
    internal static bool IsMetadataRow(IReadOnlyList<string> row) =>
        IsMetadataLabel(row[0]) || IsMetadataLabel(row[1]);

    private static bool IsMetadataLabel(string cell) => MetadataLabelPattern().IsMatch(cell);

    /// <summary>WinGet package ids are dotted tokens with no spaces or colons (e.g. "Microsoft.VisualStudioCode").</summary>
    private static bool IsPackageId(string cell) =>
        cell.Length > 0 && !cell.Any(c => char.IsWhiteSpace(c) || c == ':');

    /// <summary>
    /// Reads "Name [Id]" from the header line, the known "Key: value" fields and their indented blocks (description,
    /// release notes, tags, installer and dependencies). Returns null when the header line is missing.
    /// </summary>
    public static PackageDetails? ParseShow(string output, string requestedId)
    {
        string? name = null;
        string id = requestedId;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var tags = new List<string>();
        var dependencies = new List<string>();
        var block = new List<string>();
        string? blockField = null;
        var dependencyIndent = -1;

        void CloseBlock()
        {
            var text = string.Join('\n', block).Trim();
            if (blockField is not null && text.Length > 0)
                fields.TryAdd(blockField, text);
            block.Clear();
            blockField = null;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var full = rawLine.TrimEnd('\r').TrimEnd();
            var line = full.TrimStart();
            var indent = full.Length - line.Length;
            if (name is null)
            {
                if (HeaderPattern().Match(line) is { Success: true } header)
                {
                    name = header.Groups["name"].Value.Trim();
                    id = header.Groups["id"].Value.Trim();
                }

                continue;
            }

            if (indent > 0 || line.Length == 0)
            {
                if (blockField is not null)
                {
                    // Os blocos vêm recuados em dois espaços; o recuo extra (listas) é preservado.
                    block.Add(full.Length > 2 ? full[2..] : line);
                    continue;
                }

                if (line.Length == 0)
                    continue;

                if (dependencyIndent >= 0 && indent > dependencyIndent)
                {
                    if (!line.StartsWith("- ", StringComparison.Ordinal))
                        dependencies.Add(line);
                    continue;
                }

                dependencyIndent = -1;
                if (line.EndsWith(':') && ShowKeyAliases.TryGetValue(line[..^1], out var section) && section == "dependencies")
                {
                    dependencyIndent = indent;
                    continue;
                }

                // "Marcas:" lista uma tag por linha, sem "chave: valor".
                if (!line.Contains(": ", StringComparison.Ordinal) && !line.EndsWith(':') && fields.ContainsKey("inTags"))
                {
                    tags.Add(line);
                    continue;
                }
            }
            else
            {
                CloseBlock();
                fields.Remove("inTags");
                dependencyIndent = -1;
            }

            var separator = line.IndexOf(": ", StringComparison.Ordinal);
            var key = separator > 0 ? line[..separator] : line.TrimEnd(':');
            if (!ShowKeyAliases.TryGetValue(key.Trim(), out var field))
                continue;

            if (separator > 0)
                fields.TryAdd(field, line[(separator + 2)..].Trim());
            else if (field == "tags")
                fields["inTags"] = "1";
            else
                blockField = field;
        }

        CloseBlock();
        if (name is null)
            return null;

        var version = fields.GetValueOrDefault("version") ?? string.Empty;
        return new PackageDetails(
            new PackageIdentity(WinGetCatalog.ProviderId, id),
            name,
            version,
            fields.GetValueOrDefault("publisher"),
            fields.GetValueOrDefault("description"),
            fields.GetValueOrDefault("homepage"),
            fields.GetValueOrDefault("license"))
        {
            Author = fields.GetValueOrDefault("author"),
            LicenseUrl = fields.GetValueOrDefault("licenseUrl"),
            ReleaseNotes = fields.GetValueOrDefault("notes"),
            ReleaseNotesUrl = fields.GetValueOrDefault("notesUrl"),
            InstallerType = fields.GetValueOrDefault("installerType"),
            InstallerUrl = fields.GetValueOrDefault("installerUrl"),
            InstallerSha256 = fields.GetValueOrDefault("installerSha256"),
            ReleaseDate = fields.GetValueOrDefault("releaseDate"),
            ManifestUrl = ManifestUrlFor(id, version),
            Dependencies = dependencies,
            Tags = tags,
        };
    }

    /// <summary>Pasta do manifesto no repositório winget-pkgs; nula para ids da Microsoft Store (sem pontos).</summary>
    private static string? ManifestUrlFor(string id, string version) =>
        !id.Contains('.', StringComparison.Ordinal) || version.Length == 0 || version == "Unknown"
            ? null
            : $"https://github.com/microsoft/winget-pkgs/tree/master/manifests/{char.ToLowerInvariant(id[0])}/{id.Replace('.', '/')}/{version}";

    /// <summary>Versions follow the dashed separator line, one per line, with no spaces inside a version token.</summary>
    public static IReadOnlyList<string> ParseVersions(string output)
    {
        var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        int separator = Array.FindIndex(lines, line => IsDashedSeparator(line.Trim()));
        if (separator < 0)
            return [];

        return lines.Skip(separator + 1)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.Contains(' ') && !line.Contains('\t'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<PackageSource> ParseSources(string output)
    {
        var table = PositionalTableParser.Parse(output);
        var sources = new List<PackageSource>(table.Rows.Count);
        foreach (var row in table.Rows)
        {
            if (row.Count < 2 || string.IsNullOrWhiteSpace(row[0]))
                continue;

            sources.Add(new PackageSource(WinGetCatalog.ProviderId, row[0], string.IsNullOrWhiteSpace(row[1]) ? null : row[1]));
        }

        return sources;
    }

    private static string FirstToken(string cell)
    {
        int space = cell.IndexOf(' ');
        return space < 0 ? cell : cell[..space];
    }

    private static bool IsDashedSeparator(string line) =>
        line.Length >= 3 && line.All(c => c == '-');

    /// <summary>"Found Git [Git.Git]" in English, "Encontrado Git [Git.Git]" in Portuguese.</summary>
    [GeneratedRegex(@"^\S+ (?<name>.+) \[(?<id>[^\]]+)\]$")]
    private static partial Regex HeaderPattern();

    [GeneratedRegex(@"^(?<key>[^:]+):\s*(?<value>.*)$")]
    private static partial Regex KeyValuePattern();

    /// <summary>Detail labels WinGet prints for a search match (English and Portuguese), followed by a colon.</summary>
    [GeneratedRegex(@"^\s*(Command|Comando|Moniker|Tag|Match|Correspond[êe]ncia)\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MetadataLabelPattern();
}
