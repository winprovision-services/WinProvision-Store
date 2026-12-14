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

        var run = await _client.RunChocoAsync(
            ["search", term, "--limit-output", $"--page-size={limit.ToString(CultureInfo.InvariantCulture)}", "--no-progress"],
            null,
            cancellationToken).ConfigureAwait(false);

        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(run.ErrorCode, run.Message ?? "Falha na busca do Chocolatey.", run.NativeExitCode);
        if (!run.Value.Succeeded)
            return run.Value.FailureFor<IReadOnlyList<PackageSearchResult>>("search");

        return OperationResults.Ok(ChocolateyCatalogParser.ParseLimitOutput(run.Value.StandardOutput));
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
}

/// <summary>Pure parser for <c>choco search --limit-output</c>. No I/O, so every fixture is testable.</summary>
public static class ChocolateyCatalogParser
{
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
