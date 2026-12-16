using System.Globalization;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.NuGet;
using WinProvision.Providers.Chocolatey.Interop;

namespace WinProvision.Providers.Chocolatey.Catalog;

/// <summary>
/// Chocolatey catalog specialist: fast package search through <c>choco search</c> and version listing through the
/// lightweight <see cref="NuGetLiteClient"/> (no process spawn). It never references Installer or Inventory.
/// </summary>
public sealed class ChocolateyCatalog
{
    public const int MaxSearchLimit = 1000;

    /// <summary>Maior <c>--page-size</c> que o <c>choco search</c> aceita; acima disso ele sai com código 1.</summary>
    public const int MaxChocoPageSize = 100;

    /// <summary>Community feed used for version listing (OData V2, the same source <c>choco</c> uses).</summary>
    public static readonly NuGetFeed CommunityFeed = new("https://community.chocolatey.org/api/v2/", NuGetFeedKind.V2);

    private readonly ChocolateyClient _client;
    private readonly NuGetLiteClient _nuget;
    private readonly NuGetFeed _feed;

    public ChocolateyCatalog(ChocolateyClient client, NuGetLiteClient nuget, NuGetFeed? feed = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _nuget = nuget ?? throw new ArgumentNullException(nameof(nuget));
        _feed = feed ?? CommunityFeed;
    }

    /// <summary>Searches the catalog. A search with no matches is a successful, empty result.</summary>
    public async Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
        string query,
        int limit = 25,
        CancellationToken cancellationToken = default)
    {
        var term = query?.Trim() ?? string.Empty;
        if (!ChocolateyIdentity.IsValidArgument(term))
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(
                OperationErrorCode.InvalidArgument,
                "A consulta de busca é obrigatória e não pode começar com '-'.");
        if (limit is < 1 or > MaxSearchLimit)
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(
                OperationErrorCode.InvalidArgument,
                $"O limite de resultados deve estar entre 1 e {MaxSearchLimit}.");

        // Acima do teto do choco, o pedido vai sem paginação (como o UniGetUI, que traz todos os resultados)
        // e o corte no limite é feito aqui.
        List<string> arguments = ["search", term, "--limit-output", "--no-progress"];
        if (limit <= MaxChocoPageSize)
            arguments.Add($"--page-size={limit.ToString(CultureInfo.InvariantCulture)}");

        var run = await _client.RunChocoAsync(arguments, null, cancellationToken).ConfigureAwait(false);

        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(run.ErrorCode, run.Message ?? "Falha na busca do Chocolatey.", run.NativeExitCode);
        if (!run.Value.ListingSucceeded)
            return run.Value.FailureFor<IReadOnlyList<PackageSearchResult>>("search");

        var results = ChocolateyCatalogParser.ParseLimitOutput(run.Value.StandardOutput);
        return OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([.. results.Take(limit)]);
    }

    /// <summary>Every version the community feed offers for one package, highest first.</summary>
    public async Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(
        string packageId,
        CancellationToken cancellationToken = default)
    {
        var id = packageId?.Trim() ?? string.Empty;
        if (!ChocolateyIdentity.IsValidArgument(id) || !NuGetLiteClient.IsValidPackageId(id))
            return OperationResults.Fail<IReadOnlyList<string>>(
                OperationErrorCode.InvalidArgument,
                "O identificador do pacote é inválido para o Chocolatey.");

        var versions = await _nuget.GetVersionsAsync(_feed, id, cancellationToken).ConfigureAwait(false);
        if (versions.Value is null)
            return OperationResults.Fail<IReadOnlyList<string>>(versions.ErrorCode, versions.Message ?? $"Falha ao listar versões de '{id}'.", versions.NativeExitCode);
        if (versions.Value.Count == 0)
            return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.PackageNotFound, $"Pacote '{id}' não encontrado no Chocolatey.");

        return OperationResults.Ok(versions.Value);
    }

    /// <summary>Lists the Chocolatey sources through <c>choco source list -r</c>.</summary>
    public async Task<OperationResult<IReadOnlyList<PackageSource>>> ListSourcesAsync(CancellationToken cancellationToken = default)
    {
        var run = await _client.RunChocoAsync(["source", "list", "-r", "--no-progress"], null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageSource>>(run.ErrorCode, run.Message ?? "Falha ao listar fontes do Chocolatey.", run.NativeExitCode);
        if (!run.Value.Succeeded)
            return run.Value.FailureFor<IReadOnlyList<PackageSource>>("source list");

        return OperationResults.Ok(ChocolateyCatalogParser.ParseSources(run.Value.StandardOutput));
    }

    /// <summary>Adds a source through <c>choco source add</c>. Chocolatey needs an elevated session for this.</summary>
    public async Task<OperationResult> AddSourceAsync(string name, string url, CancellationToken cancellationToken = default)
    {
        var sourceName = name?.Trim() ?? string.Empty;
        var sourceUrl = url?.Trim() ?? string.Empty;
        if (!ChocolateyIdentity.IsValidArgument(sourceName) || !ChocolateyIdentity.IsValidArgument(sourceUrl))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "Nome e URL da fonte são obrigatórios e não podem começar com '-'.");

        var run = await _client.RunChocoAsync(["source", "add", $"-n={sourceName}", $"-s={sourceUrl}", "--no-progress"], null, cancellationToken).ConfigureAwait(false);
        return ToSourceResult(run, "source add");
    }

    /// <summary>Removes a source through <c>choco source remove</c>.</summary>
    public async Task<OperationResult> RemoveSourceAsync(string name, CancellationToken cancellationToken = default)
    {
        var sourceName = name?.Trim() ?? string.Empty;
        if (!ChocolateyIdentity.IsValidArgument(sourceName))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O nome da fonte é obrigatório e não pode começar com '-'.");

        var run = await _client.RunChocoAsync(["source", "remove", $"-n={sourceName}", "--no-progress"], null, cancellationToken).ConfigureAwait(false);
        return ToSourceResult(run, "source remove");
    }

    private static OperationResult ToSourceResult(OperationResult<ChocolateyCommandResult> run, string operation)
    {
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? $"Falha em 'choco {operation}'.", run.NativeExitCode);

        return run.Value.Succeeded
            ? OperationResult.Ok($"choco {operation}: concluído.")
            : run.Value.Failure(operation);
    }
}

/// <summary>Pure parser for <c>choco search --limit-output</c>. No I/O, so every fixture is testable.</summary>
public static class ChocolateyCatalogParser
{
    /// <summary>Parses <c>choco source list -r</c>: one <c>name|url|disabled|priority</c> line per source.</summary>
    public static IReadOnlyList<PackageSource> ParseSources(string output)
    {
        var sources = new List<PackageSource>();
        foreach (var rawLine in output.Split('\n'))
        {
            var cells = rawLine.Trim().Split('|');
            if (cells.Length < 3 || string.IsNullOrWhiteSpace(cells[0]))
                continue;

            // Chocolatey's "disabled" flag is the enabled switch; PackageSource.IsTrusted is set from its inverse.
            var disabled = string.Equals(cells[2].Trim(), "true", StringComparison.OrdinalIgnoreCase);
            sources.Add(new PackageSource(ChocolateyIdentity.ProviderId, cells[0].Trim(),
                string.IsNullOrWhiteSpace(cells[1]) ? null : cells[1].Trim(), IsTrusted: !disabled));
        }

        return sources;
    }

    /// <summary>Each result line is <c>name|version</c>. Summary lines such as "3 packages found." carry no separator and are skipped.</summary>
    public static IReadOnlyList<PackageSearchResult> ParseLimitOutput(string output)
    {
        var results = new List<PackageSearchResult>();
        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = rawLine.Split('|');
            if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
                continue;

            var name = parts[0].Trim();
            results.Add(new PackageSearchResult(
                new PackageIdentity(ChocolateyIdentity.ProviderId, name),
                name,
                parts[1].Trim()));
        }

        return results;
    }
}
