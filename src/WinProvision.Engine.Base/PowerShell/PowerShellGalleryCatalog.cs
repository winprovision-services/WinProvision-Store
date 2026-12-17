using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.NuGet;

namespace WinProvision.Engine.Base.PowerShell;

/// <summary>
/// Catalog specialist shared by both editions: search, versions and details come straight from the PowerShell Gallery
/// V2 feed (no process spawn); repositories are managed through the edition's own cmdlets.
/// </summary>
public abstract class PowerShellGalleryCatalog
{
    public static readonly NuGetFeed Gallery = new("https://www.powershellgallery.com/api/v2/", NuGetFeedKind.V2);

    public const int MaxSearchLimit = 1000;

    private readonly PowerShellHost _host;
    private readonly NuGetLiteClient _nuget;
    private readonly string _providerId;

    protected PowerShellGalleryCatalog(string providerId, PowerShellHost host, NuGetLiteClient nuget)
    {
        _providerId = providerId;
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _nuget = nuget ?? throw new ArgumentNullException(nameof(nuget));
    }

    /// <summary>Script that prints <c>name TAB location TAB trusted</c> for each repository.</summary>
    protected abstract string ListSourcesScript { get; }

    protected abstract string AddSourceScript(string nameLiteral, string urlLiteral);

    protected abstract string RemoveSourceScript(string nameLiteral);

    protected abstract string ResetSourcesScript { get; }

    public async Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(
        string query, int limit = 25, CancellationToken cancellationToken = default)
    {
        var term = query?.Trim() ?? string.Empty;
        if (term.Length == 0 || limit is < 1 or > MaxSearchLimit)
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(OperationErrorCode.InvalidArgument,
                $"Informe uma consulta e um limite entre 1 e {MaxSearchLimit}.");

        var found = await _nuget.SearchV2Async(Gallery, term, limit, cancellationToken).ConfigureAwait(false);
        if (found.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageSearchResult>>(found.ErrorCode, found.Message ?? "Falha na busca da PowerShell Gallery.");

        return OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([.. found.Value.Select(entry => new PackageSearchResult(
            new PackageIdentity(_providerId, entry.Id, "PSGallery"), entry.Id, entry.Version,
            entry.Field("Authors"), entry.Field("Description")))]);
    }

    public async Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(string packageId, CancellationToken cancellationToken = default)
    {
        var versions = await _nuget.GetVersionsAsync(Gallery, packageId?.Trim() ?? string.Empty, cancellationToken).ConfigureAwait(false);
        return versions.Value is { Count: 0 }
            ? OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.PackageNotFound, $"Pacote '{packageId}' não encontrado na PowerShell Gallery.")
            : versions;
    }

    public async Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var found = await _nuget.GetLatestV2Async(Gallery, [identity.PackageId], cancellationToken).ConfigureAwait(false);
        if (found.Value is null)
            return OperationResults.Fail<PackageDetails>(found.ErrorCode, found.Message ?? "Falha ao consultar a PowerShell Gallery.");
        if (found.Value.Count == 0)
            return OperationResults.Fail<PackageDetails>(OperationErrorCode.PackageNotFound, $"Pacote '{identity.PackageId}' não encontrado.");

        var entry = found.Value[0];
        return OperationResults.Ok(new PackageDetails(identity, entry.Id, entry.Version, entry.Field("CompanyName"),
            entry.Field("Description"), entry.Field("ProjectUrl"))
        {
            Author = entry.Field("Authors"),
            LicenseUrl = entry.Field("LicenseUrl"),
            ReleaseDate = entry.Field("Published"),
            ReleaseNotes = entry.Field("ReleaseNotes"),
            // "Name:[range]:|Name:[range]:" on the V2 feed.
            Dependencies = [.. (entry.Field("Dependencies") ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Select(dependency => dependency.Split(':')[0]).Where(name => name.Length > 0)],
            Tags = (entry.Field("Tags") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries),
        });
    }

    public async Task<OperationResult<IReadOnlyList<PackageSource>>> ListSourcesAsync(CancellationToken cancellationToken = default)
    {
        var run = await _host.RunAsync(ListSourcesScript, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageSource>>(run.ErrorCode, run.Message ?? "Falha ao listar repositórios.");
        if (!run.Value.Succeeded)
            return run.Value.FailureFor<IReadOnlyList<PackageSource>>("listar repositórios");

        return OperationResults.Ok(ParseSources(_providerId, run.Value.StandardOutput));
    }

    public static IReadOnlyList<PackageSource> ParseSources(string providerId, string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('\t'))
            .Where(cells => cells.Length >= 3 && cells[0].Length > 0)
            // PowerShellGet says "Trusted"/"Untrusted"; PSResourceGet says "True"/"False".
            .Select(cells => new PackageSource(providerId, cells[0], cells[1],
                cells[2].Equals("True", StringComparison.OrdinalIgnoreCase) || cells[2].Equals("Trusted", StringComparison.OrdinalIgnoreCase)))];
    }

    public Task<OperationResult> AddSourceAsync(string name, string url, CancellationToken cancellationToken = default)
    {
        var sourceName = name?.Trim() ?? string.Empty;
        if (!PowerShellSyntax.IsValidSourceName(sourceName)
            || !Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var address) || address.Scheme is not ("https" or "http" or "file"))
            return Task.FromResult(OperationResult.Fail(OperationErrorCode.InvalidArgument, "Informe um nome simples e uma URL completa para o repositório."));

        return MutateSourcesAsync(AddSourceScript(PowerShellSyntax.Literal(sourceName), PowerShellSyntax.Literal(address.AbsoluteUri)), "registrar repositório", cancellationToken);
    }

    public Task<OperationResult> RemoveSourceAsync(string name, CancellationToken cancellationToken = default)
    {
        var sourceName = name?.Trim() ?? string.Empty;
        return PowerShellSyntax.IsValidSourceName(sourceName)
            ? MutateSourcesAsync(RemoveSourceScript(PowerShellSyntax.Literal(sourceName)), "remover repositório", cancellationToken)
            : Task.FromResult(OperationResult.Fail(OperationErrorCode.InvalidArgument, "Nome de repositório inválido."));
    }

    public Task<OperationResult> ResetSourcesAsync(CancellationToken cancellationToken = default) =>
        MutateSourcesAsync(ResetSourcesScript, "restaurar a PSGallery", cancellationToken);

    private async Task<OperationResult> MutateSourcesAsync(string script, string operation, CancellationToken cancellationToken)
    {
        var run = await _host.RunAsync(script, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? $"Falha ao {operation}.");

        return run.Value.Succeeded
            ? OperationResult.Ok($"Concluído: {operation}.")
            : OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, run.Value.FailureMessage(operation), run.Value.ExitCode);
    }
}
