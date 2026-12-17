using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.NuGet;
using WinProvision.Engine.Base.Versioning;

namespace WinProvision.Engine.Base.PowerShell;

/// <summary>Inventory specialist shared by both editions. Read-only: installed modules and available updates.</summary>
public abstract class PowerShellModuleInventory
{
    private readonly PowerShellHost _host;
    private readonly NuGetLiteClient _nuget;
    private readonly string _providerId;

    protected PowerShellModuleInventory(string providerId, PowerShellHost host, NuGetLiteClient nuget)
    {
        _providerId = providerId;
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _nuget = nuget ?? throw new ArgumentNullException(nameof(nuget));
    }

    /// <summary>Script that prints <c>name TAB version TAB repository TAB location</c> per installed resource.</summary>
    protected abstract string ListScript { get; }

    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> ListInstalledAsync(CancellationToken cancellationToken = default)
    {
        var run = await _host.RunAsync(ListScript, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(run.ErrorCode, run.Message ?? "Falha ao listar módulos.");
        if (!run.Value.Succeeded)
            return run.Value.FailureFor<IReadOnlyList<InstalledPackage>>("listar módulos");

        var machineRoot = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return OperationResults.Ok(Parse(_providerId, run.Value.StandardOutput, machineRoot));
    }

    /// <summary>One entry per module (highest version); a location under Program Files means machine scope.</summary>
    public static IReadOnlyList<InstalledPackage> Parse(string providerId, string output, string machineRoot)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(machineRoot);

        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t', StringSplitOptions.TrimEntries))
            .Where(cells => cells.Length >= 4 && cells[0].Length > 0 && cells[1].Length > 0)
            .GroupBy(cells => cells[0], StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Aggregate((best, next) => VersionComparer.Compare(next[1], best[1]) > 0 ? next : best))
            .Select(cells => new InstalledPackage(
                new PackageIdentity(providerId, cells[0], cells[2].Length > 0 ? cells[2] : null), cells[0], cells[1],
                Scope: machineRoot.Length > 0 && cells[3].StartsWith(machineRoot, StringComparison.OrdinalIgnoreCase)
                    ? PackageScope.Machine : PackageScope.User))];
    }

    /// <summary>Compares the installed PSGallery modules with the gallery's latest stable versions.</summary>
    public async Task<OperationResult<IReadOnlyList<InstalledPackage>>> ListUpgradesAsync(CancellationToken cancellationToken = default)
    {
        var installed = await ListInstalledAsync(cancellationToken).ConfigureAwait(false);
        if (installed.Value is null)
            return installed;

        var fromGallery = installed.Value
            .Where(package => string.Equals(package.Identity.Source, "PSGallery", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var latest = await _nuget.GetLatestV2Async(PowerShellGalleryCatalog.Gallery,
            [.. fromGallery.Select(package => package.Identity.PackageId)], cancellationToken).ConfigureAwait(false);
        if (latest.Value is null)
            return OperationResults.Fail<IReadOnlyList<InstalledPackage>>(latest.ErrorCode, latest.Message ?? "Falha ao consultar atualizações.");

        var versions = latest.Value.DistinctBy(entry => entry.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(entry => entry.Id, entry => entry.Version, StringComparer.OrdinalIgnoreCase);
        return OperationResults.Ok<IReadOnlyList<InstalledPackage>>([.. fromGallery
            .Where(package => versions.TryGetValue(package.Identity.PackageId, out var newest)
                && VersionComparer.Compare(newest, package.InstalledVersion) > 0)
            .Select(package => package with { AvailableVersion = versions[package.Identity.PackageId] })]);
    }
}
